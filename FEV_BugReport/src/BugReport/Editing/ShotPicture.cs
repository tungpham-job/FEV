using System.Windows;
using System.Windows.Media;
using Fev.BugReport.Models;

namespace Fev.BugReport.Editing;

/// <summary>Hiện một ảnh cùng các hình vẽ, đã cắt, thu nhỏ vừa khung và căn giữa.</summary>
public sealed class ShotPicture : FrameworkElement
{
    public static readonly DependencyProperty ImageProperty = DependencyProperty.Register(nameof(Image), typeof(ShotImage), typeof(ShotPicture),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StateProperty = DependencyProperty.Register(nameof(State), typeof(ShotState), typeof(ShotPicture),
        new FrameworkPropertyMetadata(ShotState.Empty, FrameworkPropertyMetadataOptions.AffectsRender));

    public ShotImage? Image { get => (ShotImage?)GetValue(ImageProperty); set => SetValue(ImageProperty, value); }
    public ShotState State { get => (ShotState)GetValue(StateProperty); set => SetValue(StateProperty, value); }

    /// <summary>Phép đổi từ điểm ảnh gốc sang toạ độ của khung này. Null khi chưa có ảnh.</summary>
    public Matrix? ToView
    {
        get
        {
            if (Image is null || ActualWidth < 1 || ActualHeight < 1) return null;
            var area = ShotPainter.Visible(Image, State ?? ShotState.Empty);
            // Ảnh nhỏ được phóng tối đa 2 lần để dễ vẽ, ảnh lớn không bao giờ bị phóng
            var limit = area.Width < 500 && area.Height < 300 ? 2 : 1;
            var scale = Math.Min(limit, Math.Min(ActualWidth / area.Width, ActualHeight / area.Height));
            return new Matrix(scale, 0, 0, scale,
                (ActualWidth - area.Width * scale) / 2 - area.X * scale, (ActualHeight - area.Height * scale) / 2 - area.Y * scale);
        }
    }

    protected override void OnRender(DrawingContext target)
    {
        // Nền trong suốt để nhận chuột cả ở phần ngoài ảnh
        target.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (ToView is not { } view) return;
        var area = ShotPainter.Visible(Image!, State ?? ShotState.Empty);
        target.PushTransform(new MatrixTransform(view));
        target.PushClip(new RectangleGeometry(new Rect(area.X, area.Y, area.Width, area.Height)));
        ShotPainter.Draw(target, Image!, State ?? ShotState.Empty);
        target.Pop();
        target.Pop();
    }
}
