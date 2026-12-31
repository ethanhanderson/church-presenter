namespace ChurchPresenter.Data;

/// <summary>A box on a canvas that is turned by Angle degrees about its center, as the screens draw an object. X and Y are its top left corner before the turn.</summary>
public readonly record struct TurnedBox(double X, double Y, double W, double H, double Angle = 0)
{
    public static readonly TurnedBox Frame = new(0, 0, 1920, 1080);
    /// <summary>The smallest side that a drag can make. A line that is thinner keeps its width.</summary>
    const double Smallest = 16;

    public double Right => X + W;
    public double Bottom => Y + H;
    public double CenterX => X + W / 2;
    public double CenterY => Y + H / 2;

    public static TurnedBox Of(CanvasObject o) => new(o.X, o.Y, o.W, o.H, o.Rotation);
    public void To(CanvasObject o) => (o.X, o.Y, o.W, o.H, o.Rotation) = (X, Y, W, H, Angle);
    public TurnedBox Moved(double dx, double dy) => this with { X = X + dx, Y = Y + dy };

    static (double X, double Y) Turn(double x, double y, double degrees)
    {
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        return (x * cos - y * sin, x * sin + y * cos);
    }

    /// <summary>A point of the canvas in the coordinates of the box: from its own top left corner, along its own sides.</summary>
    public (double X, double Y) Into(double x, double y) { var (a, b) = Turn(x - CenterX, y - CenterY, -Angle); return (a + W / 2, b + H / 2); }
    /// <summary>The other way: a point in the coordinates of the box on the canvas.</summary>
    public (double X, double Y) Out(double x, double y) { var (a, b) = Turn(x - W / 2, y - H / 2, Angle); return (a + CenterX, b + CenterY); }
    public bool Contains(double x, double y) { var (a, b) = Into(x, y); return a >= 0 && b >= 0 && a <= W && b <= H; }
    public bool Meets(TurnedBox o) => X < o.Right && o.X < Right && Y < o.Bottom && o.Y < Bottom;

    /// <summary>The straight box around this one.</summary>
    public TurnedBox Outer
    {
        get
        {
            if (Angle == 0) return this;
            var (sin, cos) = Math.SinCos(Angle * Math.PI / 180);
            double w = Math.Abs(W * cos) + Math.Abs(H * sin), h = Math.Abs(W * sin) + Math.Abs(H * cos);
            return new(CenterX - w / 2, CenterY - h / 2, w, h);
        }
    }

    /// <summary>The straight box around all of them. Requires: there is one.</summary>
    public static TurnedBox Around(IEnumerable<TurnedBox> boxes)
    {
        var all = boxes.Select(b => b.Outer).ToList();
        double x = all.Min(b => b.X), y = all.Min(b => b.Y);
        return new(x, y, all.Max(b => b.Right) - x, all.Max(b => b.Bottom) - y);
    }

    /// <summary>
    /// The box after a drag of a handle. Ensures: the opposite side or corner stays where it is, or the center with
    /// <paramref name="fromCenter"/>; the size is in whole pixels.
    /// </summary>
    /// <param name="handle">Where the handle is, from 0 to 1 along each side. 0.5 leaves that side alone.</param>
    public TurnedBox Resized((double X, double Y) handle, double dx, double dy, bool keepShape, bool fromCenter)
    {
        var (lx, ly) = Turn(dx, dy, -Angle);
        double by = fromCenter ? 2 : 1, sx = Math.Sign(handle.X - 0.5), sy = Math.Sign(handle.Y - 0.5);
        double w = W + sx * lx * by, h = H + sy * ly * by;
        if (keepShape && W > 0 && H > 0)
        {
            double k = sy == 0 || sx != 0 && Math.Abs(w - W) / W > Math.Abs(h - H) / H ? w / W : h / H;
            (w, h) = (W * k, H * k);
        }
        (w, h) = (Math.Max(Math.Clamp(Math.Round(W), 1, Smallest), Math.Round(w)), Math.Max(Math.Clamp(Math.Round(H), 1, Smallest), Math.Round(h)));
        double ax = fromCenter ? 0.5 : 1 - handle.X, ay = fromCenter ? 0.5 : 1 - handle.Y;
        var fixedAt = Out(ax * W, ay * H);
        var (ox, oy) = Turn((ax - 0.5) * w, (ay - 0.5) * h, Angle);
        double x = fixedAt.X - ox - w / 2, y = fixedAt.Y - oy - h / 2;
        return new(Angle == 0 ? Math.Round(x) : x, Angle == 0 ? Math.Round(y) : y, w, h, Angle);
    }

    /// <summary>Where a part of <paramref name="from"/> goes when that box becomes this one. Both are straight.</summary>
    public TurnedBox Carry(TurnedBox from, TurnedBox part)
    {
        double kx = from.W > 0 ? W / from.W : 1, ky = from.H > 0 ? H / from.H : 1;
        var (sin, cos) = Math.SinCos(part.Angle * Math.PI / 180);
        double w = Math.Round(part.W * (kx * cos * cos + ky * sin * sin)), h = Math.Round(part.H * (ky * cos * cos + kx * sin * sin));
        return new(Math.Round(X + (part.CenterX - from.X) * kx - w / 2), Math.Round(Y + (part.CenterY - from.Y) * ky - h / 2), w, h, part.Angle);
    }

    /// <summary>The box after a turn about a point. The angle stays from -180 to 180.</summary>
    public TurnedBox Turned(double by, double aboutX, double aboutY)
    {
        var (x, y) = Turn(CenterX - aboutX, CenterY - aboutY, by);
        double angle = Math.Round((Angle + by + 540) % 360 - 180, 1);
        return new(Math.Round(aboutX + x - W / 2, 1), Math.Round(aboutY + y - H / 2, 1), W, H, angle == -180 ? 180 : angle);
    }
}
