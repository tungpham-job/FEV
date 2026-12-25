using System.Windows;
using System.Windows.Media.Animation;

namespace FuruToolLauncher.UI;

/// <summary>Chuyển động theo chuẩn Windows 11: nhanh lúc đầu, chậm dần về cuối.</summary>
internal static class Motion
{
    private static readonly KeySpline Decelerate = CreateSpline(0, 0, 0, 1);
    private static readonly KeySpline Linear = CreateSpline(0, 0, 1, 1);

    /// <param name="from">null thì chạy tiếp từ giá trị đang có.</param>
    public static void Play(IAnimatable target, DependencyProperty property, double? from, double to, int milliseconds,
        bool linear = false, Action? done = null)
    {
        var animation = new DoubleAnimationUsingKeyFrames();
        if (from is { } start) animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(start, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        animation.KeyFrames.Add(new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(milliseconds)), linear ? Linear : Decelerate));
        if (done is not null) animation.Completed += (_, _) => done();
        target.BeginAnimation(property, animation);
    }

    private static KeySpline CreateSpline(double x1, double y1, double x2, double y2)
    {
        var spline = new KeySpline(x1, y1, x2, y2);
        spline.Freeze();
        return spline;
    }
}