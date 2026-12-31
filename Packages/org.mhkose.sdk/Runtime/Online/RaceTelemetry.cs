using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using MHK.Core;
using MHK.Karts;
using MHK.Modding;
using MHK.Race;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Online
{
    public sealed partial class RaceTelemetry : MonoBehaviour
    {
        const string ConsentPrefix = "7d|";
        const ushort TraceRace = 539;
        const int MaxBatch = 32;
        const int MaxBytes = 48 * 1024;
        static readonly TimeSpan Timeout = TimeSpan.FromSeconds(6);
        [AutoStaticsCleanup] static RaceTelemetry active;
        [AutoStaticsCleanup] static int consentGeneration;
        [AutoStaticsCleanup] public static string LastReport { get; private set; }
        [AutoStaticsCleanup] public static string LastStatus { get; private set; }

        public static bool Consented(UserSettings settings, string gameServer) =>
            !string.IsNullOrEmpty(gameServer) && settings.telemetryConsent is { } consent &&
            consent.StartsWith(ConsentPrefix, StringComparison.Ordinal) &&
            consent.AsSpan(ConsentPrefix.Length).SequenceEqual(gameServer.AsSpan());

        public static void Enable(UserSettings settings, string gameServer) =>
            settings.telemetryConsent = ConsentPrefix + gameServer;

        /// <summary>Keeps the consent for the former address of the release server, because it is still the same server.</summary>
        internal static void MoveFormerServer(UserSettings settings)
        {
            if (settings.telemetryConsent is { } consent && consent.StartsWith(ConsentPrefix, StringComparison.Ordinal) &&
                OnlineEndpoint.IsFormerServer(consent.Substring(ConsentPrefix.Length)))
                Enable(settings, OnlineEndpoint.ReleaseServer);
        }

        public static bool Enabled => Consented(GameRoot.Instance.Settings, OnlineService.Endpoint?.Text);

        internal static void Disable(UserSettings settings)
        {
            settings.telemetryConsent = "";
            consentGeneration++;
            if (active != null) active.Stop(false);
            LastReport = LastStatus = null;
        }

        [Serializable]
        sealed class Info
        {
            public string trace, race, track, mode, variant, kart, driver;
            public int slot, trackVersion, laps, racers, boxes, pool, effects;
            public List<string> mods = new();
        }

        [Serializable]
        internal struct Sample
        {
            public long at, tick, @ref;
            public string @event, content;
            public float x, y, z, speed;
            public int lap, health, charges, received, frameMs, errors, reason, rtt, worlds, dropped, clockOffset, gapMs;
            public uint epoch, plan, cursor, request, sequence;
            public bool rolling, canReceive, stalled, synced;
        }

        [Serializable]
        sealed class Batch
        {
            public Info info = new();
            public List<Sample> samples = new(MaxBatch);
        }

        RaceManager race;
        OnlineRace online;
        Kart player;
        OnlineEndpoint destination;
        readonly Batch batch = new();
        RacePhase phase;
        float nextSample, nextUpload, maxFrame;
        int errors, received, charges, health;
        bool stopped;
        bool interrupted;
        Task sending;
        OnlineConnection upload;

        static string Id(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 128) return "";
            foreach (var c in value)
                if (!(c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || ".-_+@".IndexOf(c) >= 0))
                    return "";
            return value;
        }

        internal void Begin(RaceManager manager)
        {
            var root = GameRoot.Instance;
            destination = OnlineService.Endpoint;
            active = this;
            race = manager;
            online = manager.Online;
            var info = batch.info;
            info.trace = LastReport = Guid.NewGuid().ToString("N");
            LastStatus = "Recording";
            info.race = online != null ? unchecked((ulong)online.RaceId).ToString(CultureInfo.InvariantCulture) : "";
            info.slot = online != null ? online.LocalSlot : -1;
            info.mode = manager.Session.mode.ToString();
            info.track = ContentManifests.IsContentId(manager.Session.CurrentTrackId) ? manager.Session.CurrentTrackId : "unknown";
            info.variant = Id(manager.Session.CurrentVariantKey);
            info.racers = manager.Session.racers.Count;
            foreach (var pack in root.Content.Packs)
            {
                if (info.mods.Count == 64) break;
                var label = Id(pack.packId + "@" + pack.version);
                if (label.Length > 0) info.mods.Add(label);
            }
            if (online != null)
            {
                Trace(online.RaceId, info.trace);
                online.Pushed += OnPush;
            }
            Application.logMessageReceived += CountError;
            phase = manager.Phase;
            Record("loading");
            var now = Time.realtimeSinceStartup;
            nextSample = now + 2f;
            nextUpload = now + 12f;
        }

        static void Trace(long raceId, string trace) => OnlineService.Notify(TraceRace, w =>
        {
            w.I64(raceId);
            w.String(trace, 32);
        });

        void CountError(string message, string stack, LogType type)
        {
            if (type is LogType.Exception or LogType.Error or LogType.Assert) errors++;
        }

        void Update()
        {
            var now = Time.realtimeSinceStartup;
            maxFrame = Mathf.Max(maxFrame, Time.unscaledDeltaTime);
            if (race.LoadFailed) { Record("loadFailed"); Stop(true); return; }
            if (race.IsOnline && (online == null || online.Recovering || !OnlineService.IsLoggedIn))
            {
                if (!interrupted) Record("disconnected");
                interrupted = true;
                if (online == null) Stop(true);
                return;
            }
            if (interrupted)
            {
                interrupted = false;
                if (!Enabled || destination.Text != OnlineService.EndpointText) { Stop(false); return; }
                Trace(online.RaceId, batch.info.trace);
                Record("resumed");
            }
            if (player == null && race.LocalPlayer != null && !race.LocalPlayer.IsRemote)
            {
                player = race.LocalPlayer;
                player.Respawned += OnRespawn;
                player.Effects.Started += OnEffect;
                player.Effects.Ended += OnEndEffect;
                batch.info.driver = Id(player.Setup.characterId);
                batch.info.kart = Id(player.Setup.kartId);
                health = player.Health;
            }
            if (phase != race.Phase)
            {
                phase = race.Phase;
                Record(phase.ToString().ToLowerInvariant());
                if (phase == RacePhase.Results) { Stop(true); return; }
            }
            if (player != null)
            {
                var inv = player.Inventory;
                if (inv.Received != received) Record("pickup");
                else if (inv.Charges < charges) Record("chargeSpent");
                if (health != player.Health) Record("health");
                received = inv.Received;
                charges = inv.Charges;
                health = player.Health;
            }
            if (now >= nextSample)
            {
                Record("state");
                nextSample = now + 2f;
                maxFrame = 0;
            }
            if (now >= nextUpload && (sending == null || sending.IsCompleted))
            {
                Flush();
                nextUpload = now + 12f;
            }
        }

        void OnRespawn(Kart kart) => Record("respawn");
        void OnEffect(StatusEffectDefinition effect, Kart source) => Record("effectStart", effect.Id);
        void OnEndEffect(StatusEffectDefinition effect) => Record("effectEnd", effect.Id);

        void OnPush(IRacePush push)
        {
            var slot = batch.info.slot;
            switch (push)
            {
                case ItemGranted grant when grant.slot == slot: Record("granted", grant.powerupId, grant.boxId, request: grant.requestId); break;
                case ItemDenied deny when deny.slot == slot: Record("denied", null, deny.boxId, deny.reason, deny.requestId); break;
                case ContactApplied contact when contact.victimSlot == slot || contact.attackerSlot == slot:
                    Record("contact", contact.effectId, contact.useId, sequence: contact.sequence);
                    break;
                case RacePlan: Record("plan"); break;
                case AiHost: Record("handover"); break;
                case RaceGo: Record("go"); break;
                case ItemUsed use when use.slot == slot: Record("use", use.powerupId, use.useId); break;
                case ItemUseRejected reject: Record("rejected", null, reject.useId, reject.reason); break;
                case HitApplied hit when hit.attackerSlot == slot || hit.victimSlot == slot:
                    Record(hit.victimSlot == slot ? "hitTaken" : "hitDealt", hit.effectId, hit.useId);
                    break;
                case HitForce force: Record("hitForce", force.effectId, force.useId); break;
                case PlayerLeftRace left when left.slot == slot:
                    Record(left.outcome == PlayerLeftRace.Desync ? "desync" : "left", null, 0, left.outcome);
                    Stop(true);
                    break;
            }
        }

        void Record(string kind, string content = null, long reference = 0, int reason = 0, uint request = 0, uint sequence = 0)
        {
            var s = new Sample
            {
                at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), tick = race != null ? race.RaceTicks : 0,
                @event = kind, @ref = reference, reason = reason, request = request, sequence = sequence,
                errors = errors, frameMs = Mathf.RoundToInt(maxFrame * 1000),
            };
            if (player != null)
            {
                var p = player.transform.position;
                s.x = Finite(p.x);
                s.y = Finite(p.y);
                s.z = Finite(p.z);
                s.health = player.Health;
                if (player.Progress != null) s.lap = player.Progress.Lap;
                if (player.Physics != null && player.Physics.Body != null) s.speed = Finite(player.Physics.Body.linearVelocity.magnitude);
                var inv = player.Inventory;
                if (inv != null)
                {
                    s.charges = inv.Charges;
                    s.received = inv.Received;
                    s.rolling = inv.Rolling;
                    s.canReceive = inv.CanReceive;
                    if (content == null && inv.Held != null) content = inv.Held.Id;
                }
            }
            s.content = Id(content);
            if (online != null) online.MeasureNetwork(ref s);
            if (batch.samples.Count == MaxBatch) batch.samples.RemoveAt(1);
            batch.samples.Add(s);
        }

        static float Finite(float v) => float.IsFinite(v) ? v : 0;

        void OnDisable()
        {
            if (active != this || stopped) return;
            Record("left");
            Stop(true);
        }

        void Stop(bool send)
        {
            stopped = true;
            if (active == this) active = null;
            Application.logMessageReceived -= CountError;
            if (online != null)
            {
                online.Pushed -= OnPush;
                Trace(online.RaceId, "");
            }
            if (player != null)
            {
                player.Respawned -= OnRespawn;
                if (player.Effects != null)
                {
                    player.Effects.Started -= OnEffect;
                    player.Effects.Ended -= OnEndEffect;
                }
            }
            if (send) Flush();
            else
            {
                batch.samples.Clear();
                CloseUpload();
            }
            enabled = false;
        }

        void Flush()
        {
            var info = batch.info;
            if (race != null)
            {
                info.laps = race.Laps;
                if (race.Variant != null)
                {
                    info.trackVersion = race.Variant.ContentVersion;
                    info.variant = Id(race.Variant.Key);
                }
            }
            if (online != null && online.Loaded != null)
            {
                info.boxes = online.Loaded.boxes.Count;
                info.pool = online.Loaded.pool.Count;
                info.effects = online.Loaded.effects.Count;
            }
            var json = batch.samples.Count > 0 ? JsonUtility.ToJson(batch) : null;
            sending = UploadAsync(sending, consentGeneration, json, stopped, Application.exitCancellationToken);
            batch.samples.Clear();
        }

        void CloseUpload()
        {
            upload?.Dispose();
            upload = null;
        }

        async Task UploadAsync(Task previous, int generation, string json, bool last, CancellationToken exit)
        {
            if (previous != null) await previous;
            if (json == null || generation != consentGeneration || exit.IsCancellationRequested)
            {
                CloseUpload();
                return;
            }
            string status;
            try
            {
                if (upload == null || !upload.IsOpen)
                {
                    CloseUpload();
                    upload = await OnlineConnection.ConnectAsync(destination, Timeout, exit);
                    if (generation != consentGeneration || exit.IsCancellationRequested) return;
                    var hello = await upload.RequestAsync(MessageType.Hello, OnlineService.Greeting().Write, Timeout);
                    if (!hello.Ok) throw new OnlineException(hello.message);
                }
                if (generation != consentGeneration || exit.IsCancellationRequested) return;
                var result = await upload.RequestAsync(MessageType.RaceTelemetry, w =>
                {
                    w.Bool(true);
                    w.String(json, MaxBytes);
                }, Timeout);
                status = result.Ok ? "Sent" : "Server refused the report";
            }
            catch (OperationCanceledException) when (exit.IsCancellationRequested) { return; }
            catch (OnlineException)
            {
                CloseUpload();
                status = "Upload failed";
            }
            finally
            {
                if (last || generation != consentGeneration || exit.IsCancellationRequested) CloseUpload();
            }
            if (generation == consentGeneration && LastReport == batch.info.trace) LastStatus = status;
        }
    }

    public sealed partial class OnlineRace
    {
        internal void MeasureNetwork(ref RaceTelemetry.Sample s)
        {
            s.epoch = Epoch;
            s.plan = PlanRevision;
            s.cursor = EventCursor;
            if (udp == null) return;
            s.rtt = Mathf.Clamp(udp.RttMs, 0, 65535);
            s.worlds = (int)udp.Worlds;
            s.dropped = (int)udp.Dropped;
            s.stalled = ConnectionTrouble || udp.Failure != null;
            s.synced = udp.Synced;
            s.clockOffset = (int)udp.ClockOffsetMs;
            var last = udp.LastWorldMs;
            if (last >= 0) s.gapMs = (int)Math.Max(0, udp.LocalNowMs - last);
        }
    }
}
