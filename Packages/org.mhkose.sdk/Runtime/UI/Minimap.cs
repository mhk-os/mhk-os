using System.Collections.Generic;
using MHK.Karts;
using MHK.Race;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>
    /// Shows the followed racer's <see cref="TrackMinimap"/> segment with driver portraits, bot dots and
    /// <see cref="MinimapBlip"/> markers. Call <see cref="Tick"/> once per frame.
    /// </summary>
    [UxmlElement]
    public partial class Minimap : VisualElement
    {
        const int SampleNodes = -2, SamplePoints = 72;
        const float SampleRadiusX = 120f, SampleRadiusY = 65f, SampleWaveX = 10f, SampleDent = 60f, SampleDentShift = 0.5f;
        const float SampleWidth = 10f;
        static readonly float[] SampleKarts = { 1.5f, 2.6f, 4.2f, 0.4f };

        // Largest map box at scale 1 and the space kept free above it, in reference-resolution (1920x1080) panel pixels.
        const float BaseWidth = 300f, BaseHeight = 220f, TopReserve = 260f, MinBoxHeight = 80f;
        // Clamp the median road width in map pixels. Per-node widths would draw blobs at forks.
        const float MinStrokePx = 5f, MaxStrokePx = 12f, AbsoluteMinStrokePx = 3f;
        const float OutlinePx = 2.5f, ShadowPx = 2f, ShadowOffsetPx = 3f;
        const float DefaultWidth = 8f, UnsetWidth = 1.01f, MinPxPerMetre = 0.01f;
        const float DotPx = 17f, MinDotPx = 11f, TouchDotFactor = 1.25f, MinBlipScale = 0.2f;
        const float RingBorderShare = 0.24f, MinRingBorder = 2.5f, DotBorderShare = 0.14f, MinDotBorder = 1.5f;
        const float DriverScale = 1.8f, EliminatedAlpha = 0.35f;
        const int RotationSteps = 60;
        const float RotationStepDeg = 3f, RotationStartDeg = -87f, RotationTolerance = 0.96f;

        static readonly CustomStyleProperty<Color> TrackProp = new("--minimap-track"), OutlineProp = new("--minimap-outline"),
            ShadowProp = new("--minimap-shadow"), PlayerProp = new("--minimap-player"), OpponentProp = new("--minimap-opponent"),
            DotBorderProp = new("--minimap-dot-border"), RingFillProp = new("--minimap-ring-fill");

        Color trackColor = new(0.96f, 0.965f, 0.973f, 1f), outlineColor = new(0.09f, 0.098f, 0.114f, 0.92f), shadowColor = new(0f, 0f, 0f, 0.4f);
        Color playerColor = new(0.2f, 0.92f, 0.25f, 1f), opponentColor = new(0.95f, 0.15f, 0.12f, 1f);
        Color dotBorderColor = new(0.09f, 0.098f, 0.114f, 0.95f), ringFillColor = new(0.09f, 0.098f, 0.114f, 0.35f);

        sealed class Line
        {
            /// <summary>Rotated top-down coordinates in metres.</summary>
            public Vector2[] points;
            public bool closed;
            public float cos, sin;
            public Vector2 center;

            public Vector2 Rotate(Vector2 p) => new(p.x * cos - p.y * sin, p.x * sin + p.y * cos);
        }

        sealed class Dot
        {
            public VisualElement element;
            public float size = -1f;
            public Color color = Color.clear;
            public bool visible = true;
            public bool ring, eliminated;
            public Texture2D portrait;
        }

        bool touch;
        readonly VisualElement map, trackLayer;
        readonly List<Line> lines = new();
        readonly List<Dot> dots = new();
        readonly float[] fits = new float[RotationSteps];

        TrackRuntime source;
        Texture2D samplePortrait;
        int sourceNodes = -1;
        TrackMinimap layoutMap;
        int segment;
        Vector2 extent;
        float medianWidth = DefaultWidth;
        float pxPerMetre, pad, strokePx, width, height, dotSize;
        Vector2 appliedScale = -Vector2.one;
        float appliedAvailable = -1f;
        bool shown = true;

        public Minimap()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("hud-minimap");
            map = new VisualElement { pickingMode = PickingMode.Ignore };
            map.AddToClassList("hud-minimap-map");
            Add(map);
            trackLayer = new VisualElement { pickingMode = PickingMode.Ignore };
            trackLayer.AddToClassList("hud-minimap-track");
            trackLayer.generateVisualContent += DrawTrack;
            map.Add(trackLayer);
            if (Application.isPlaying) SetShown(false);
            else
            {
                map.style.width = BaseWidth;
                map.style.height = BaseHeight;
            }
            RegisterCallback<CustomStyleResolvedEvent>(OnCustomStyle);
        }

        void OnCustomStyle(CustomStyleResolvedEvent e)
        {
            var s = e.customStyle;
            s.ReadColor(TrackProp, ref trackColor);
            s.ReadColor(OutlineProp, ref outlineColor);
            s.ReadColor(ShadowProp, ref shadowColor);
            s.ReadColor(PlayerProp, ref playerColor);
            s.ReadColor(OpponentProp, ref opponentColor);
            s.ReadColor(DotBorderProp, ref dotBorderColor);
            s.ReadColor(RingFillProp, ref ringFillColor);
            trackLayer.MarkDirtyRepaint();
            for (var i = 0; i < dots.Count; i++) dots[i].color = Color.clear;
        }

        /// <summary>Touch mode (<c>.touch</c>) enlarges kart dots and places the map above the touch buttons by default.</summary>
        [UxmlAttribute]
        public bool TouchMode
        {
            get => touch;
            set
            {
                if (touch == value) return;
                touch = value;
                EnableInClassList("touch", value);
                appliedScale = -Vector2.one;
            }
        }

        /// <summary>Per-frame update. <paramref name="scale"/> is the map box size per axis (UI layout, 1 = default size).</summary>
        public void Tick(Vector2 scale)
        {
            // The scene is current before overlays load and the reverse variant reorders the same nodes.
            var race = RaceManager.Current;
            var track = race != null && race.Phase == RacePhase.Loading ? null : TrackRuntime.Current;
            if (track != source || CountNodes(track) != sourceNodes) Generate(track);
            if (lines.Count == 0)
            {
                SetShown(false);
                return;
            }
            SetShown(true);
            if (lines.Count > 1 && race != null) FollowRacer(race);
            Fit(scale);
            UpdateDots(race != null ? race.Online : null);
        }

        /// <summary>Draws the sample track and karts in the UI Layout screen each frame at box size <paramref name="scale"/>.</summary>
        public void TickSample(Vector2 scale)
        {
            if (source != null || sourceNodes != SampleNodes) GenerateSample();
            SetShown(true);
            Fit(scale);
            for (var i = 0; i < SampleKarts.Length; i++)
            {
                var p = SamplePoint(SampleKarts[i]);
                var player = i == SampleKarts.Length - 1;
                SetDot(i, new Vector3(p.x, 0f, p.y), player ? playerColor : opponentColor,
                    player ? dotSize * DriverScale : dotSize, portrait: player ? samplePortrait : null);
            }
            HideUnusedDots(SampleKarts.Length);
        }

        void Fit(Vector2 scale)
        {
            var available = parent != null ? parent.layout.height : float.NaN;
            if (float.IsNaN(available)) available = 0f;
            if (scale != appliedScale || !Mathf.Approximately(available, appliedAvailable)) Relayout(scale, available);
        }

        void SetShown(bool value)
        {
            if (shown == value) return;
            shown = value;
            this.SetVisible(value);
        }

        static int CountNodes(TrackRuntime track)
        {
            if (track == null) return -1;
            return track.MainPath != null ? track.MainPath.Count : 0;
        }

        void Generate(TrackRuntime track)
        {
            source = track;
            sourceNodes = CountNodes(track);
            lines.Clear();
            appliedScale = -Vector2.one;
            layoutMap = null;
            if (sourceNodes < 2) return;
            var path = track.MainPath;
            layoutMap = new TrackMinimap(path, track.Portals);
            for (var l = 0; l < layoutMap.SegmentCount; l++)
            {
                var points = new Vector2[layoutMap.PointCount(l)];
                for (var i = 0; i < points.Length; i++)
                {
                    var p = layoutMap.GetPoint(l, i);
                    points[i] = new Vector2(p.x, p.z);
                }
                lines.Add(new Line { points = points, closed = layoutMap.Closed });
            }
            medianWidth = MedianWidth(path);
            FitLines();
        }

        void GenerateSample()
        {
            source = null;
            sourceNodes = SampleNodes;
            var drivers = Core.GameRoot.Instance?.Content?.All<Modding.CharacterDefinition>();
            samplePortrait = drivers is { Count: > 0 } ? drivers[0].Portrait : null;
            layoutMap = null;
            lines.Clear();
            appliedScale = -Vector2.one;
            var points = new Vector2[SamplePoints];
            for (var i = 0; i < SamplePoints; i++) points[i] = SamplePoint(i * 2f * Mathf.PI / SamplePoints);
            lines.Add(new Line { points = points, closed = true });
            medianWidth = SampleWidth;
            FitLines();
        }

        static Vector2 SamplePoint(float t) => new(SampleRadiusX * Mathf.Cos(t) + SampleWaveX * Mathf.Cos(3f * t),
            SampleRadiusY * Mathf.Sin(t) - SampleDent * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t + SampleDentShift)), 8f));

        void FitLines()
        {
            // Orient each page once. A common box and pixels per metre keep the HUD still through a crossing.
            segment = 0;
            extent = Vector2.zero;
            foreach (var line in lines)
            {
                ChooseRotation(line);
                var pts = line.points;
                for (var i = 0; i < pts.Length; i++) pts[i] = line.Rotate(pts[i]);
                Bounds(pts, 1f, 0f, out var x0, out var y0, out var x1, out var y1);
                line.center = new Vector2(x0 + x1, y0 + y1) * 0.5f;
                extent = Vector2.Max(extent, new Vector2(x1 - x0, y1 - y0));
            }
            trackLayer.MarkDirtyRepaint();
        }

        static float MedianWidth(TrackPath path)
        {
            if (path == null || path.Count == 0) return DefaultWidth;
            var widths = new List<float>(path.Count);
            for (var i = 0; i < path.Count; i++)
            {
                var w = path.GetNodeWidth(i);
                if (w > UnsetWidth) widths.Add(w);
            }
            if (widths.Count == 0) return DefaultWidth;
            widths.Sort();
            return widths[widths.Count / 2];
        }

        void ChooseRotation(Line line)
        {
            var bestFit = 0f;
            for (var step = 0; step < RotationSteps; step++)
            {
                // -87..90 degrees (+180 would only flip the map). Near-equal fits prefer north-up below.
                var a = StepDegrees(step) * Mathf.Deg2Rad;
                Bounds(line.points, Mathf.Cos(a), Mathf.Sin(a), out var x0, out var y0, out var x1, out var y1);
                var fit = Mathf.Min(BaseWidth / Mathf.Max(x1 - x0, 1f), BaseHeight / Mathf.Max(y1 - y0, 1f));
                fits[step] = fit;
                bestFit = Mathf.Max(bestFit, fit);
            }
            var bestAngle = 0f;
            var bestAbs = float.MaxValue;
            for (var step = 0; step < RotationSteps; step++)
            {
                var deg = StepDegrees(step);
                if (fits[step] < bestFit * RotationTolerance || Mathf.Abs(deg) >= bestAbs) continue;
                bestAbs = Mathf.Abs(deg);
                bestAngle = deg;
            }
            line.cos = Mathf.Cos(bestAngle * Mathf.Deg2Rad);
            line.sin = Mathf.Sin(bestAngle * Mathf.Deg2Rad);
        }

        static float StepDegrees(int step) => step * RotationStepDeg + RotationStartDeg;

        static void Bounds(Vector2[] pts, float c, float s, out float x0, out float y0, out float x1, out float y1)
        {
            x0 = y0 = float.MaxValue;
            x1 = y1 = float.MinValue;
            for (var i = 0; i < pts.Length; i++)
            {
                var p = pts[i];
                var rx = p.x * c - p.y * s;
                var ry = p.x * s + p.y * c;
                x0 = Mathf.Min(x0, rx);
                x1 = Mathf.Max(x1, rx);
                y0 = Mathf.Min(y0, ry);
                y1 = Mathf.Max(y1, ry);
            }
        }

        void Relayout(Vector2 scale, float available)
        {
            appliedScale = scale;
            appliedAvailable = available;
            var w = Mathf.Max(extent.x, 1f);
            var h = Mathf.Max(extent.y, 1f);
            var boxW = BaseWidth * scale.x;
            var boxH = BaseHeight * scale.y;
            if (available > 0f) boxH = Mathf.Min(boxH, Mathf.Max(MinBoxHeight, available - BottomAndFrame() - TopReserve));
            var lineScale = Mathf.Min(scale.x, scale.y);
            var maxStroke = Mathf.Max(AbsoluteMinStrokePx, MaxStrokePx * lineScale);
            var minStroke = Mathf.Max(AbsoluteMinStrokePx, MinStrokePx * lineScale);
            pad = 0.5f * maxStroke + OutlinePx + ShadowPx + ShadowOffsetPx;
            pxPerMetre = Mathf.Max(MinPxPerMetre, Mathf.Min((boxW - 2f * pad) / w, (boxH - 2f * pad) / h));
            strokePx = Mathf.Clamp(medianWidth * pxPerMetre, minStroke, maxStroke);
            width = w * pxPerMetre + 2f * pad;
            height = h * pxPerMetre + 2f * pad;
            map.style.width = width;
            map.style.height = height;
            dotSize = Mathf.Max(MinDotPx, DotPx * Mathf.Sqrt(lineScale)) * (touch ? TouchDotFactor : 1f);
            trackLayer.MarkDirtyRepaint();
        }

        float BottomAndFrame()
        {
            var bottom = resolvedStyle.bottom;
            if (float.IsNaN(bottom)) bottom = 0f;
            var frame = resolvedStyle.paddingTop + resolvedStyle.paddingBottom + resolvedStyle.borderTopWidth + resolvedStyle.borderBottomWidth;
            if (float.IsNaN(frame)) frame = 0f;
            return bottom + frame;
        }

        Vector2 MapRotated(Vector2 r)
        {
            var center = lines[segment].center;
            return new Vector2((r.x - center.x + extent.x * 0.5f) * pxPerMetre + pad,
                (center.y - r.y + extent.y * 0.5f) * pxPerMetre + pad);
        }

        void DrawTrack(MeshGenerationContext ctx)
        {
            if (lines.Count == 0 || pxPerMetre <= 0f) return;
            var painter = ctx.painter2D;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
            var outline = strokePx + 2f * OutlinePx;
            StrokeLine(painter, shadowColor, outline + 2f * ShadowPx, ShadowOffsetPx);
            StrokeLine(painter, outlineColor, outline, 0f);
            StrokeLine(painter, trackColor, strokePx, 0f);
        }

        void StrokeLine(Painter2D painter, Color color, float lineWidth, float dy)
        {
            painter.strokeColor = color;
            painter.lineWidth = lineWidth;
            var line = lines[segment];
            var pts = line.points;
            var offset = new Vector2(0f, dy);
            painter.BeginPath();
            painter.MoveTo(MapRotated(pts[0]) + offset);
            for (var i = 1; i < pts.Length; i++) painter.LineTo(MapRotated(pts[i]) + offset);
            if (line.closed) painter.ClosePath();
            painter.Stroke();
        }

        // The camera itself can still be on the previous side. The target also covers spectators and ghost replays.
        void FollowRacer(RaceManager race)
        {
            var target = race.ChaseCamera != null ? race.ChaseCamera.Target : null;
            if (target == null || target is Object obj && obj == null)
            {
                if (race.TimeTrial != null && race.TimeTrial.Spectated != null) target = race.TimeTrial.Spectated;
                else if (race.LocalPlayer != null) target = race.LocalPlayer;
                else return;
            }
            var position = target is Kart kart ? KartPosition(kart) : target.transform.position;
            var next = layoutMap.SegmentAt(position);
            if (next < 0 || next == segment) return;
            segment = next;
            trackLayer.MarkDirtyRepaint();
        }

        // Interpolated transforms can still show the approach on the physics tick that moves the kart.
        Vector3 KartPosition(Kart kart) => layoutMap.Closed ? kart.transform.position : kart.Physics.Body.position;

        internal static Color RemoteColor(int slot) =>
            Color.HSVToRGB(Mathf.Repeat(0.46f + 0.72f * Mathf.Repeat(slot * 0.618034f, 1f), 1f), 0.7f, 1f);

        void UpdateDots(Online.OnlineRace online)
        {
            var used = 0;
            var blips = MinimapBlip.All;
            for (var i = 0; i < blips.Count; i++)
            {
                var b = blips[i];
                if (b == null) continue;
                var position = b.transform.position;
                if (layoutMap.SegmentAt(position) != segment) continue;
                SetDot(used++, position, b.color, dotSize * Mathf.Max(MinBlipScale, b.size), b.ring);
            }
            // Draw the local player over remote drivers, and both over bots.
            var karts = Kart.All;
            for (var pass = 0; pass < 3; pass++)
            {
                if (pass == 1 && online == null) continue;
                for (var i = 0; i < karts.Count; i++)
                {
                    var k = karts[i];
                    if (k == null || k.IsHuman != (pass == 2)) continue;
                    var remote = !k.IsHuman && online != null && !online.IsAiKart(k);
                    if (remote != (pass == 1)) continue;
                    var position = KartPosition(k);
                    if (layoutMap.SegmentAt(position) != segment) continue;
                    var color = k.IsHuman ? playerColor : remote ? RemoteColor(k.Setup.onlineSlot) : opponentColor;
                    var portrait = pass != 0 && k.Character != null ? k.Character.Portrait : null;
                    SetDot(used++, position, color, pass == 0 ? dotSize : dotSize * DriverScale,
                        portrait: portrait, eliminated: k.Eliminated);
                }
            }
            HideUnusedDots(used);
        }

        void HideUnusedDots(int used)
        {
            for (var i = used; i < dots.Count; i++)
            {
                var d = dots[i];
                if (!d.visible) continue;
                d.visible = false;
                d.element.SetVisible(false);
            }
        }

        void SetDot(int index, Vector3 world, Color color, float size, bool ring = false, Texture2D portrait = null, bool eliminated = false)
        {
            var d = EnsureDot(index);
            if (!d.visible)
            {
                d.visible = true;
                d.element.SetVisible(true);
            }
            if (d.eliminated != eliminated)
            {
                d.eliminated = eliminated;
                d.element.style.opacity = eliminated ? EliminatedAlpha : 1f;
            }
            var restyle = d.ring != ring || d.portrait != portrait;
            d.ring = ring;
            if (d.portrait != portrait)
            {
                d.portrait = portrait;
                d.element.SetImage(portrait);
            }
            if (restyle || !Mathf.Approximately(d.size, size)) ApplyDotSize(d, size, ring);
            if (restyle || d.color != color) ApplyDotColor(d, color, ring);
            var m = MapRotated(lines[segment].Rotate(new Vector2(world.x, world.z)));
            m.x = Mathf.Clamp(m.x, 0f, width);
            m.y = Mathf.Clamp(m.y, 0f, height);
            d.element.style.translate = new Translate(m.x - size * 0.5f, m.y - size * 0.5f);
        }

        Dot EnsureDot(int index)
        {
            while (dots.Count <= index)
            {
                var e = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
                e.AddToClassList("hud-minimap-dot");
                map.Add(e);
                dots.Add(new Dot { element = e });
            }
            return dots[index];
        }

        static void ApplyDotSize(Dot d, float size, bool ring)
        {
            d.size = size;
            var s = d.element.style;
            s.width = size;
            s.height = size;
            var border = ring ? Mathf.Max(MinRingBorder, size * RingBorderShare) : Mathf.Max(MinDotBorder, size * DotBorderShare);
            s.borderLeftWidth = border;
            s.borderRightWidth = border;
            s.borderTopWidth = border;
            s.borderBottomWidth = border;
        }

        void ApplyDotColor(Dot d, Color color, bool ring)
        {
            d.color = color;
            var s = d.element.style;
            s.backgroundColor = ring ? ringFillColor : d.portrait != null ? dotBorderColor : color;
            var border = ring || d.portrait != null ? color : dotBorderColor;
            if (!ring && d.portrait == null) border.a *= color.a;
            s.borderLeftColor = border;
            s.borderRightColor = border;
            s.borderTopColor = border;
            s.borderBottomColor = border;
        }
    }
}
