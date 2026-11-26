namespace HardwareMonitoR.Core;

public readonly record struct RectD(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;
    public double Bottom => Top + Height;
}

public enum Edge { Left, Right, Top, Bottom, TopLeft, TopRight, BottomLeft, BottomRight }
