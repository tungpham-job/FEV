using System.IO;
using System.Text.Json.Serialization;

namespace Fev.BugReport.Models;

/// <summary>
/// Cài đặt của từng người dùng. Các mục của bản cũ (chọn thư mục dùng chung, ứng dụng được test, phiên bản)
/// không còn; file cài đặt cũ vẫn đọc được vì các mục lạ được bỏ qua.
/// </summary>
public sealed record AppSettings
{
    /// <summary>Thư mục dùng chung cố định: nơi báo cáo được lưu lên và nhật ký lưu, tải.</summary>
    public const string SharedRoot = @"E:\_社内作業\_BugReport";

    public static readonly string[] DefaultDepartments = ["配", "制分", "開発"];

    public string LocalPath { get; init; } =
        Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments), "BugReport");

    public string HotkeyRegion { get; init; } = "Ctrl+Shift+1";
    public string HotkeyWindow { get; init; } = "Ctrl+Shift+2";
    public string HotkeyScreen { get; init; } = "Ctrl+Shift+3";
    public string HotkeyVideo { get; init; } = "Ctrl+Shift+4";

    /// <summary>Khi quay video: con trỏ chuột (hiện, làm nổi, ẩn) và có vẽ vòng tròn khi click không.</summary>
    public RecordCursor RecordCursor { get; init; } = RecordCursor.Normal;
    public bool RecordClicks { get; init; }

    /// <summary>Chất lượng ảnh, video xuất ra: Nhỏ gọn (mặc định) hoặc Giữ như file gốc. Video luôn không có tiếng.</summary>
    public ExportQuality ExportQuality { get; init; } = ExportQuality.Compact;

    [JsonIgnore]
    public RecordLook RecordLook => new(RecordCursor, RecordClicks, ExportQuality);

    /// <summary>Thông tin báo cáo lần trước đã nhập, để điền sẵn cho báo cáo mới.</summary>
    public string LastToolName { get; init; } = "";
    public string LastToolCode { get; init; } = "";
    public string LastDepartment { get; init; } = "";
    public string LastProposer { get; init; } = "";

    /// <summary>Các bộ phận và tên công cụ đã từng nhập, dùng làm gợi ý.</summary>
    public string[] Departments { get; init; } = DefaultDepartments;
    public string[] ToolNames { get; init; } = [];

    /// <summary>Kho media: ảnh và video vừa chụp, luôn ở máy cá nhân.</summary>
    [JsonIgnore]
    public string QueuePath => Path.Combine(LocalPath, "queue");

    /// <summary>Báo cáo đang sửa. Thư mục bugs của bản cũ được để nguyên, không mở nữa.</summary>
    [JsonIgnore]
    public string ReportPath => Path.Combine(LocalPath, "report");
}