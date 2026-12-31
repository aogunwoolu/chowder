using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Chowder;

/// <summary>
/// A small wireframe-style laptop drawn with plain vector maths: about 16 corner points and a few dozen
/// lines are rotated, projected to 2D and painted back to front. There is no 3D engine, no mesh and no
/// render loop. It only redraws while you drag it or while the lid is moving, so it costs nothing at rest.
/// </summary>
public sealed class LaptopView : FrameworkElement
{
    // Model size in arbitrary units. The origin is the middle of the hinge.
    private const double HalfWidth = 1.6, Depth = 2.2, BaseHeight = 0.13, LidThickness = 0.06;
    private const double OpenAngle = 108, ClosedAngle = 0;
    private const double DefaultYaw = -34, DefaultPitch = 22;

    private double _yaw = DefaultYaw, _pitch = DefaultPitch, _zoom = 1;
    private double _lid = OpenAngle, _lidTarget = OpenAngle;
    private Point _dragFrom;
    private bool _dragging, _animating;
    private TimeSpan _lastFrame;

    private static readonly Brush Body = Frozen(new SolidColorBrush(Color.FromRgb(10, 10, 10)));
    private static readonly Pen Edge = Frozen(new Pen(Brushes.White, 1.4) { LineJoin = PenLineJoin.Round });
    private static readonly Pen Fine = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(190, 255, 255, 255)), 0.8));

    // In high contrast the drawing uses the person's own colours.
    private static (Brush Body, Pen Edge, Pen Fine) Colours() => SystemParameters.HighContrast
        ? (SystemColors.WindowBrush, new Pen(SystemColors.WindowTextBrush, 2) { LineJoin = PenLineJoin.Round }, new Pen(SystemColors.WindowTextBrush, 1))
        : (Body, Edge, Fine);

    private void OnSystemColours(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.HighContrast)) InvalidateVisual();
    }

    private readonly record struct V3(double X, double Y, double Z)
    {
        public static V3 operator +(V3 a, V3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static V3 operator -(V3 a, V3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static V3 operator *(V3 a, double k) => new(a.X * k, a.Y * k, a.Z * k);
        public double Dot(V3 b) => X * b.X + Y * b.Y + Z * b.Z;
    }

    // A box face: four corner indices (0-7, bit 0 = x, bit 1 = y, bit 2 = z) and its outward normal.
    private static readonly (int A, int B, int C, int D, V3 N)[] Faces =
    {
        (0, 2, 6, 4, new V3(-1, 0, 0)), (1, 3, 7, 5, new V3(1, 0, 0)),
        (0, 1, 5, 4, new V3(0, -1, 0)), (2, 3, 7, 6, new V3(0, 1, 0)),
        (0, 1, 3, 2, new V3(0, 0, -1)), (4, 5, 7, 6, new V3(0, 0, 1)),
    };
    private const int FaceBottom = 2, FaceTop = 3;

    // Surface details (keyboard, trackpad, screen) as line segments attached to one face of a part.
    private static readonly List<(V3, V3)> KeyboardLines = BuildKeyboard();
    private static readonly List<(V3, V3)> ScreenLines = Rect(-1.44, 1.44, 0.2, 2.06, y: -0.001);

    public event Action? ContextRequested;

    /// <summary>Extra size multiplier, for small placements like the tray menu.</summary>
    public double Scale { get; set; } = 1;

    public LaptopView()
    {
        Cursor = Cursors.SizeAll;
        ClipToBounds = true;
        Loaded += (_, _) => SystemParameters.StaticPropertyChanged += OnSystemColours;
        Unloaded += (_, _) => SystemParameters.StaticPropertyChanged -= OnSystemColours;
#if DEBUG
        // Development aid: CHOWDER_PREVIEW_VIEW="yaw,pitch" sets the starting angle in Debug builds.
        if (Environment.GetEnvironmentVariable("CHOWDER_PREVIEW_VIEW")?.Split(',') is [var y, var p])
        {
            _yaw = double.Parse(y, System.Globalization.CultureInfo.InvariantCulture);
            _pitch = double.Parse(p, System.Globalization.CultureInfo.InvariantCulture);
        }
#endif
    }

    /// <summary>Opens or closes the lid, animating only if it changed.</summary>
    public void SetLidOpen(bool open)
    {
        var target = open ? OpenAngle : ClosedAngle;
        if (Math.Abs(target - _lidTarget) < 0.01) return;
        _lidTarget = target;
        if (!IsLoaded) { _lid = target; return; }
        StartAnimation();
    }

    public void ResetView()
    {
        _yaw = DefaultYaw; _pitch = DefaultPitch; _zoom = 1;
        InvalidateVisual();
    }

    // Interaction

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) { ResetView(); return; }
        _dragging = true;
        _dragFrom = e.GetPosition(this);
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!_dragging) return;
        var p = e.GetPosition(this);
        _yaw += (p.X - _dragFrom.X) * 0.5;
        _pitch = Math.Clamp(_pitch + (p.Y - _dragFrom.Y) * 0.4, -80, 85);
        _dragFrom = p;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        _dragging = false;
        ReleaseMouseCapture();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        _zoom = Math.Clamp(_zoom * Math.Pow(1.1, e.Delta / 120.0), 0.6, 1.9);
        InvalidateVisual();
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        ContextRequested?.Invoke();
        base.OnMouseRightButtonUp(e);
    }

    // Lid animation: hooks the render loop only while the lid is moving.

    private void StartAnimation()
    {
        if (_animating) return;
        _animating = true;
        _lastFrame = TimeSpan.Zero;
        CompositionTarget.Rendering += OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        var dt = _lastFrame == TimeSpan.Zero ? 1 / 60.0 : Math.Min(0.05, (now - _lastFrame).TotalSeconds);
        _lastFrame = now;

        _lid += (_lidTarget - _lid) * Math.Min(1, dt * 9);
        if (Math.Abs(_lidTarget - _lid) < 0.25)
        {
            _lid = _lidTarget;
            CompositionTarget.Rendering -= OnFrame;
            _animating = false;
        }
        InvalidateVisual();
    }

    // Rendering

    protected override void OnRender(DrawingContext dc)
    {
        var size = RenderSize;
        // Transparent fill so the whole area takes mouse input.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(size));
        if (size.Width < 10 || size.Height < 10) return;

        var (body, edge, fine) = Colours();
        // Keep the model centred as the lid moves: a closed laptop is a flat slab, an open one is tall.
        var t = _lid / OpenAngle;
        var modelCentre = new V3(0, 0.02 + 0.55 * t, 1.1 - 0.4 * t);
        var view = new Camera(_yaw, _pitch, _zoom * Scale, size, modelCentre);
        var lidRad = _lid * Math.PI / 180;

        var parts = new[]
        {
            new Part(Box(-HalfWidth, HalfWidth, -BaseHeight, 0, 0, Depth), p => p, FaceTop, KeyboardLines),
            new Part(Box(-HalfWidth, HalfWidth, 0.008, 0.008 + LidThickness, 0.01, Depth), p => Hinge(p, lidRad), FaceBottom, ScreenLines),
        };

        // Paint the farther part first.
        var order = new List<(double Depth, Part Part, V3[] World)>(2);
        foreach (var part in parts)
        {
            var world = new V3[8];
            var centre = new V3(0, 0, 0);
            for (var i = 0; i < 8; i++) { world[i] = view.ToCamera(part.Place(part.Corners[i])); centre += world[i]; }
            order.Add((centre.Z / 8, part, world));
        }
        order.Sort((a, b) => a.Depth.CompareTo(b.Depth)); // more negative Z is farther away

        foreach (var (_, part, world) in order)
        {
            for (var f = 0; f < Faces.Length; f++)
            {
                var face = Faces[f];
                var normal = view.RotateOnly(part.PlaceNormal(face.N, lidRad, part == parts[1]));
                var mid = (world[face.A] + world[face.B] + world[face.C] + world[face.D]) * 0.25;
                if (normal.Dot(view.Eye - mid) <= 0) continue; // facing away

                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    ctx.BeginFigure(view.Project(world[face.A]), true, true);
                    ctx.PolyLineTo(new[] { view.Project(world[face.B]), view.Project(world[face.C]), view.Project(world[face.D]) }, true, true);
                }
                g.Freeze();
                dc.DrawGeometry(body, edge, g);

                if (f == part.DetailFace)
                {
                    foreach (var (a, b) in part.Details)
                        dc.DrawLine(fine, view.Project(view.ToCamera(part.Place(a))), view.Project(view.ToCamera(part.Place(b))));
                }
            }
        }
    }

    private sealed record Part(V3[] Corners, Func<V3, V3> Place, int DetailFace, List<(V3, V3)> Details)
    {
        public V3 PlaceNormal(V3 n, double lidRad, bool isLid) => isLid ? RotateX(n, lidRad) : n;
    }

    /// <summary>Rotates a lid point up around the hinge (the X axis through the origin).</summary>
    private static V3 Hinge(V3 p, double angle) => RotateX(p, angle);

    private static V3 RotateX(V3 p, double a)
    {
        double c = Math.Cos(a), s = Math.Sin(a);
        return new V3(p.X, p.Y * c + p.Z * s, -p.Y * s + p.Z * c);
    }

    private readonly struct Camera
    {
        private readonly double _cy, _sy, _cp, _sp, _focal, _distance, _ox, _oy;
        private readonly V3 _centre;
        public V3 Eye => new(0, 0, _distance);

        public Camera(double yawDeg, double pitchDeg, double zoom, Size size, V3 centre)
        {
            _centre = centre;
            var yaw = yawDeg * Math.PI / 180;
            var pitch = pitchDeg * Math.PI / 180;
            _cy = Math.Cos(yaw); _sy = Math.Sin(yaw);
            _cp = Math.Cos(pitch); _sp = Math.Sin(pitch);
            _distance = 9;
            _focal = Math.Min(size.Width, size.Height) * 1.55 * zoom;
            _ox = size.Width / 2; _oy = size.Height / 2;
        }

        public V3 RotateOnly(V3 p)
        {
            var x = p.X * _cy + p.Z * _sy;
            var z = -p.X * _sy + p.Z * _cy;
            var y = p.Y * _cp - z * _sp;
            z = p.Y * _sp + z * _cp;
            return new V3(x, y, z);
        }

        public V3 ToCamera(V3 p) => RotateOnly(p - _centre);

        public Point Project(V3 p)
        {
            var d = Math.Max(0.5, _distance - p.Z);
            return new Point(_ox + _focal * p.X / d, _oy - _focal * p.Y / d);
        }
    }

    private static V3[] Box(double x0, double x1, double y0, double y1, double z0, double z1)
    {
        var v = new V3[8];
        for (var i = 0; i < 8; i++)
            v[i] = new V3((i & 1) == 0 ? x0 : x1, (i & 2) == 0 ? y0 : y1, (i & 4) == 0 ? z0 : z1);
        return v;
    }

    private static List<(V3, V3)> Rect(double x0, double x1, double z0, double z1, double y)
    {
        V3 a = new(x0, y, z0), b = new(x1, y, z0), c = new(x1, y, z1), d = new(x0, y, z1);
        return new() { (a, b), (b, c), (c, d), (d, a) };
    }

    private static List<(V3, V3)> BuildKeyboard()
    {
        const double y = 0.001, x0 = -1.36, x1 = 1.36, z0 = 0.22, z1 = 1.16;
        var lines = Rect(x0, x1, z0, z1, y);
        const int rows = 5, cols = 14;
        for (var r = 1; r < rows; r++)
        {
            var z = z0 + (z1 - z0) * r / rows;
            lines.Add((new V3(x0, y, z), new V3(x1, y, z)));
        }
        for (var c = 1; c < cols; c++)
        {
            var x = x0 + (x1 - x0) * c / cols;
            lines.Add((new V3(x, y, z0), new V3(x, y, z1)));
        }
        lines.AddRange(Rect(-0.52, 0.52, 1.36, 2.0, y)); // trackpad
        return lines;
    }

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }
}
