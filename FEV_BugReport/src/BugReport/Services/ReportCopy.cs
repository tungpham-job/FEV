using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Windows;
using System.Windows.Media.Imaging;
using Fev.BugReport.Editing;
using Fev.BugReport.Models;

namespace Fev.BugReport.Services;

/// <summary>Nội dung sao chép của một báo cáo: chữ thường, và HTML kèm ảnh đã che để dán vào email hoặc Word.</summary>
public static class ReportCopy
{
    private const int MaxShownWidth = 800;

    /// <summary>Ảnh không mở được hoặc mất phần sửa bị bỏ qua, số lượng ghi vào <paramref name="skipped"/>.</summary>
    public static DataObject Build(BugItem bug, IReadOnlyList<Shot> shots, out int skipped)
    {
        skipped = 0;
        var images = new StringBuilder();
        foreach (var shot in shots)
        {
            // Không đọc được phần sửa nghĩa là có thể thiếu vùng che, nên không gửi ảnh đó đi
            if (shot.EditUnreadable || shot.LoadFull() is not { } full)
            {
                skipped++;
                continue;
            }
            var flat = ShotPainter.Flatten(full, shot.State);
            var width = Math.Min(MaxShownWidth, flat.PixelWidth);
            var height = Math.Max(1, (int)Math.Round((double)flat.PixelHeight * width / flat.PixelWidth));
            images.Append(CultureInfo.InvariantCulture,
                $"<p>{Encode(shot.IsVideo ? $"{shot.Name} ({shot.VideoLength}), ảnh đại diện của video {Path.GetFileName(shot.VideoPath)}" : shot.Name)}<br><img width=\"{width}\" height=\"{height}\" src=\"data:image/png;base64,{Convert.ToBase64String(ToPng(flat))}\"></p>");
        }

        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, TextOf(bug));
        data.SetData(DataFormats.Html, WrapHtml(HtmlOf(bug) + images));
        return data;
    }

    public static string TextOf(BugItem bug) => string.Join("\r\n",
        $"[{bug.Code}] {bug.DisplayTitle}",
        $"Mức độ: {Labels.Of(bug.Severity)}",
        $"Trạng thái: {Labels.Of(bug.Status)}",
        "",
        "Bước tái hiện:",
        Lines(bug.Steps),
        "",
        "Kết quả thực tế:",
        Lines(bug.Actual),
        "",
        "Kết quả mong đợi:",
        Lines(bug.Expected),
        "",
        $"Môi trường: {EnvironmentOf(bug)}");

    /// <summary>Bọc theo định dạng HTML của clipboard Windows; các vị trí tính bằng byte UTF-8.</summary>
    public static string WrapHtml(string body)
    {
        const string header = "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
        const string before = "<html><head><meta charset=\"utf-8\"></head><body><!--StartFragment-->";
        const string after = "<!--EndFragment--></body></html>";
        var start = string.Format(CultureInfo.InvariantCulture, header, 0, 0, 0, 0).Length;
        var fragment = start + before.Length;
        var end = fragment + Encoding.UTF8.GetByteCount(body);
        return string.Format(CultureInfo.InvariantCulture, header, start, end + after.Length, fragment, end) + before + body + after;
    }

    private static string HtmlOf(BugItem bug) =>
        $"<p><b>[{bug.Code}] {Encode(bug.DisplayTitle)}</b><br>Mức độ: {Labels.Of(bug.Severity)}<br>Trạng thái: {Labels.Of(bug.Status)}</p>" +
        $"<p><b>Bước tái hiện</b><br>{Encode(bug.Steps)}</p>" +
        $"<p><b>Kết quả thực tế</b><br>{Encode(bug.Actual)}</p>" +
        $"<p><b>Kết quả mong đợi</b><br>{Encode(bug.Expected)}</p>" +
        $"<p><b>Môi trường</b><br>{Encode(EnvironmentOf(bug))}</p>";

    public static string EnvironmentOf(BugItem bug)
    {
        var from = bug.Environment;
        string[] parts = [from.Windows, from.Display, from.Machine.Length > 0 ? $"Tên máy: {from.Machine}" : "", $"{from.AppName} {from.AppVersion}".Trim(),
            bug.CreatedAt.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)];
        return string.Join(", ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
    }

    private static string Lines(string text) => text.ReplaceLineEndings("\r\n").TrimEnd();

    private static string Encode(string text) => WebUtility.HtmlEncode(text.ReplaceLineEndings("\n").TrimEnd()).Replace("\n", "<br>");

    public static byte[] ToPng(BitmapSource image)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}