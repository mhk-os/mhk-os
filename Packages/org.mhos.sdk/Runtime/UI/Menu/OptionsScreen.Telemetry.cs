using System;
using System.Text;
using MHK.Core;
using MHK.Online;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    public partial class OptionsScreen
    {
        enum Page { Options, Telemetry, Reports }

        [Serializable]
        sealed class Summary
        {
            public string trace, race, track, mode, platform, outcome;
            public int slot, build, clientCount, serverCount, peakRtt, dropped, errors;
            public long updated;
        }

        [Serializable]
        sealed class ReportList { public Summary[] rows; }

        [Serializable]
        sealed class Report
        {
            public Summary summary;
            public RaceTelemetry.Sample[] client, server;
        }

        Page page;
        int request;
        string export;
        Summary[] reports;
        TextField filter;

        void BindTelemetry()
        {
            page = Page.Options;
            filter = Q<TextField>("report-filter");
            filter.textEdition.placeholder = "Track, race or report ID";
            filter.RegisterValueChangedCallback(_ => FillList());
            OnClick("telemetry", () => ShowPage(Page.Telemetry));
            OnClick("share", ToggleSharing);
            OnClick("dashboard", () => ShowPage(Page.Reports));
            OnClick("reload-reports", Reload);
            OnClick("copy-report", () =>
            {
                GUIUtility.systemCopyBuffer = export;
                Root.SetText("copy-label", "Copied");
            });
            Root.SetText("telemetry-label", RaceTelemetry.Enabled ? "Telemetry: On" : "Telemetry: Off");
            OnlineService.Changed += SessionChanged;
        }

        protected override void Unbind()
        {
            OnlineService.Changed -= SessionChanged;
            request++;
            export = null;
            reports = null;
            filter = null;
            base.Unbind();
        }

        protected override void GoBack()
        {
            if (page == Page.Options) { base.GoBack(); return; }
            Click();
            ShowPage(page == Page.Reports ? Page.Telemetry : Page.Options);
        }

        void ShowPage(Page next)
        {
            request++;
            page = next;
            SetVisible("main", next == Page.Options);
            SetVisible("telemetry-page", next == Page.Telemetry);
            SetVisible("reports-page", next == Page.Reports);
            SetVisible("telemetry", next == Page.Options);
            SetVisible("share", next == Page.Telemetry);
            SetVisible("dashboard", false);
            SetVisible("reload-reports", next == Page.Reports);
            SetVisible("copy-report", next == Page.Reports);
            Root.SetText("title", next == Page.Reports ? "Race reports" : next.ToString());
            if (next != Page.Reports)
            {
                reports = null;
                Q<ScrollView>("report-list").Clear();
                ClearDetail("");
            }
            if (next == Page.Options)
            {
                Root.SetText("telemetry-label", RaceTelemetry.Enabled ? "Telemetry: On" : "Telemetry: Off");
                FocusLater(Q<Button>("telemetry"));
            }
            else if (next == Page.Telemetry)
            {
                SessionChanged();
                FocusLater(Q<Button>("back"));
            }
            else
            {
                filter.SetValueWithoutNotify("");
                Reload();
                FocusLater(Q<Button>("reload-reports"));
            }
        }

        void RefreshConsent()
        {
            var server = OnlineService.Endpoint;
            var on = RaceTelemetry.Enabled;
            Root.SetText("sharing", on ? "Race reports are on" : "Race reports are off");
            Root.SetText("share-label", on ? "Stop sharing" : "Share race reports");
            Root.SetText("race-destination", server == null ? "Check your game server in Account." :
                $"Your game sends singleplayer and multiplayer reports to {server.Host}.");
            Q<Label>("race-destination").tooltip = server?.Text ?? "";
            Q<Button>("share").SetEnabled(server != null);
            Root.SetText("last-report", RaceTelemetry.LastReport == null ? "" : $"Last report: {RaceTelemetry.LastReport} ({RaceTelemetry.LastStatus})");
        }

        void ToggleSharing()
        {
            if (RaceTelemetry.Enabled) RaceTelemetry.Disable(Settings);
            else RaceTelemetry.Enable(Settings, OnlineService.Endpoint.Text);
            GameRoot.Instance.SaveSettings();
            RefreshConsent();
        }

        void SessionChanged()
        {
            if (page == Page.Reports) { ShowPage(Page.Telemetry); return; }
            if (page != Page.Telemetry) return;
            RefreshConsent();
            SetVisible("dashboard", false);
            request++;
            if (OnlineService.IsLoggedIn) CheckAccessAsync(request).LogExceptionsAndForget();
        }

        async Awaitable CheckAccessAsync(int id)
        {
            var result = await OnlineService.Call(MessageType.AdminTelemetry, w => w.String(""), true);
            if (request == id && result.Ok) SetVisible("dashboard", true);
        }

        void Reload()
        {
            reports = null;
            Q<ScrollView>("report-list").Clear();
            Root.SetText("report-count", "Loading reports...");
            FetchAsync("list", ++request).LogExceptionsAndForget();
        }

        void ClearDetail(string title)
        {
            export = null;
            Root.SetText("report-title", title);
            Root.SetText("report-stats", "");
            Root.SetText("report-events", "");
            Root.SetText("copy-label", "Copy JSON");
            Q<Button>("copy-report").SetEnabled(false);
        }

        async Awaitable FetchAsync(string key, int id)
        {
            ClearDetail("Loading...");
            var result = await OnlineService.Call(MessageType.AdminTelemetry, w => w.String(key, 32), r => r.String(1024 * 1024), true);
            if (id != request) return;
            if (!result.Ok)
            {
                if (result.result.status is Status.Forbidden or Status.NotLoggedIn or Status.SessionInvalid) ShowPage(Page.Telemetry);
                else
                {
                    if (reports == null) Root.SetText("report-count", "Unable to load reports");
                    ClearDetail(result.result.message);
                }
                return;
            }
            try
            {
                if (key == "list")
                {
                    reports = JsonUtility.FromJson<ReportList>(result.value)?.rows;
                    if (reports == null) throw new ArgumentException();
                    ClearDetail(reports.Length > 0 ? "Select a report" : "No reports yet");
                    FillList();
                }
                else
                {
                    var report = JsonUtility.FromJson<Report>(result.value);
                    if (report?.summary?.trace != key) throw new ArgumentException();
                    ShowReport(report);
                    export = result.value;
                    Q<Button>("copy-report").SetEnabled(true);
                }
            }
            catch (ArgumentException) { ClearDetail("Invalid report data"); }
        }

        void FillList()
        {
            if (reports == null) return;
            var list = Q<ScrollView>("report-list");
            list.Clear();
            var query = filter.value.Trim();
            var count = 0;
            foreach (var row in reports)
            {
                if (row?.trace == null || row.trace.Length != 32 || row.track == null || row.race == null) continue;
                if (!row.track.Contains(query, StringComparison.OrdinalIgnoreCase) && !row.race.Contains(query, StringComparison.OrdinalIgnoreCase)
                    && !row.trace.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                var time = DateTimeOffset.FromUnixTimeMilliseconds(row.updated).LocalDateTime;
                var label = row.race.Length == 0 ? row.mode : $"Race {row.race} / Slot {row.slot}";
                var button = new Button(() =>
                {
                    Click();
                    FetchAsync(row.trace, ++request).LogExceptionsAndForget();
                }) { enableRichText = false, text = $"{time:HH:mm}   {row.track}\n{label}   {row.outcome}" };
                button.AddToClassList("mhk-button");
                button.AddToClassList("small");
                if (row.outcome == "desync" || row.errors > 0) button.AddToClassList("danger");
                button.RegisterCallback<FocusInEvent>(_ => list.ScrollTo(button));
                list.Add(button);
                count++;
            }
            Root.SetText("report-count", count == 1 ? "1 report in the last 7 days" : $"{count} reports in the last 7 days");
        }

        void ShowReport(Report report)
        {
            var s = report.summary;
            Root.SetText("report-title", $"{s.track} ({s.outcome})");
            var online = !string.IsNullOrEmpty(s.race);
            var session = online ? $"Race {s.race}   Slot {s.slot}" : $"Singleplayer   {s.mode}";
            var build = s.clientCount == 0 ? "No client upload" : $"{s.platform}   Build {s.build}";
            var stats = online
                ? $"Peak ping {s.peakRtt} ms   Dropped {s.dropped}   Errors {s.errors}\nClient samples {s.clientCount}   Server samples {s.serverCount}"
                : $"Samples {s.clientCount}   Errors {s.errors}   Uploads received {s.serverCount}";
            Root.SetText("report-stats", $"{session}   {build}\n{s.trace}\n{stats}");
            var b = new StringBuilder();
            Timeline(b, "Client", report.client);
            if (online) Timeline(b, "Server", report.server);
            Root.SetText("report-events", b.ToString());
            Q<ScrollView>("report-scroll").scrollOffset = Vector2.zero;
        }

        static void Timeline(StringBuilder b, string source, RaceTelemetry.Sample[] samples)
        {
            if (samples == null || samples.Length == 0) return;
            b.AppendLine().Append(source).AppendLine("   /   Recent events by race tick");
            var start = samples.Length;
            var count = 0;
            while (start > 0 && count < 24)
                if (Interesting(samples[--start])) count++;
            if (count == 0) b.AppendLine("No recent events");
            for (var i = start; i < samples.Length; i++)
            {
                var o = samples[i];
                if (!Interesting(o)) continue;
                b.Append(o.tick).Append("    ").Append(o.@event);
                if (!string.IsNullOrEmpty(o.content)) b.Append(' ').Append(o.content);
                if (o.@event == "plan") b.Append(' ').Append(o.plan);
                else if (o.@event is "ack" or "resumed") b.Append("   plan ").Append(o.plan);
                if (o.@event is "handover" or "recovery" or "resumed") b.Append("   host epoch ").Append(o.epoch);
                if (o.cursor != 0) b.Append("   event ").Append(o.cursor);
                if (o.request != 0) b.Append("   request ").Append(o.request);
                if (o.sequence != 0) b.Append("   contact ").Append(o.sequence);
                if (o.reason != 0) b.Append("   reason ").Append(o.reason);
                if (o.stalled || o.gapMs > 500) b.Append("   gap ").Append(o.gapMs).Append(" ms");
                b.AppendLine();
            }
        }

        static bool Interesting(RaceTelemetry.Sample s) => s.@event is not ("state" or "received") || s.stalled || s.gapMs > 500;
    }
}
