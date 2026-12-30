using System.ComponentModel;
using Fev.BugReport.Models;
using Fev.BugReport.Services;

namespace Fev.BugReport.ViewModels;

/// <summary>
/// Người dùng nhận theo tên máy. Máy 開発: đổi được Bộ phận, Người đề xuất, Trạng thái; thấy Phân công, Sửa, Xoá, Xem Log.
/// Máy 設計: Bộ phận, Người đề xuất, Trạng thái bị khoá. Máy chưa đăng ký (hoặc không đọc được danh sách): không có nút quản lý, không gửi được báo cáo.
/// </summary>
public sealed partial class MainViewModel
{
    private UserDirectory _users = UserDirectory.Load();

    public UserDirectory Users => _users;

    public bool CanManage => _users.Me?.Department == UserDirectory.Development;
    private bool IsDesignMachine => _users.Me?.Department == UserDirectory.Design;
    public bool CanEditPeople => !IsDesignMachine;
    public bool CanChangeStatus => !IsDesignMachine;

    /// <summary>Chỉ máy có trong danh sách mới gửi được báo cáo; máy khác vẫn chụp, soạn được.</summary>
    public bool CanSend => _users.Me is not null;

    /// <summary>Máy chưa đăng ký thì gõ tay Người đề xuất; máy đã đăng ký thì chỉ chọn trong danh sách.</summary>
    public bool ProposerFromList => _users.Me is not null;

    /// <summary>Có danh sách người 開発 thì Người phụ trách chỉ chọn trong đó.</summary>
    public bool AssigneeFromList => _users.NamesOf(UserDirectory.Development).Length > 0;

    public string[] ProposerNames => _users.Me is null ? [] : _users.NamesOf(Report.Department);

    /// <summary>Họ tên ghi vào nhật ký và báo cáo.</summary>
    public string UserName => _users.Me?.Name ?? System.Environment.MachineName;

    /// <summary>Nhắc ở thanh dưới cùng khi không nhận ra người dùng.</summary>
    public string UserNotice => _users.Me is not null ? ""
        : _users.Loaded ? $"Máy {System.Environment.MachineName} chưa được đăng ký, chưa gửi được báo cáo"
        : "Chưa lấy được thông tin người dùng, chưa gửi được báo cáo";

    /// <summary>Đọc lại danh sách (mở tool, gửi xong một báo cáo, bấm Làm mới).</summary>
    public void ReloadUsers() => UseUsers(UserDirectory.Load());

    private void UseUsers(UserDirectory users)
    {
        _users = users;
        foreach (var name in new[] { nameof(Users), nameof(CanManage), nameof(CanEditPeople), nameof(CanChangeStatus), nameof(CanSend), nameof(ProposerFromList), nameof(AssigneeFromList), nameof(UserNotice) })
            Raise(name);
        ApplyMe(fresh: false);
        RefreshProposerNames();
        RefreshAssigneeNames();
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Thay danh sách tên trong ô Người đề xuất mà không làm mất tên đang chọn.</summary>
    private void RefreshProposerNames()
    {
        var keep = Report.Proposer;
        Raise(nameof(ProposerNames));
        // Ô chọn tự xoá chữ khi danh sách bị thay
        Report.Proposer = keep;
    }

    /// <summary>
    /// Điền Bộ phận, Người đề xuất theo máy đang dùng cho báo cáo mới. Báo cáo tải về để sửa thì giữ nguyên;
    /// máy 開発 đã chọn người khác thì cũng giữ, máy 設計 thì luôn là chính mình.
    /// </summary>
    private void ApplyMe(bool fresh)
    {
        if (_users.Me is not { } me || Report.SourceId.Length > 0) return;
        if (!fresh && !IsDesignMachine && Report.Department.Length > 0 && Report.Proposer.Length > 0) return;
        Report.Department = me.Department;
        Report.Proposer = me.Name;
    }

    /// <summary>Đổi Bộ phận: người đề xuất thuộc bộ phận khác thì để trống để chọn lại.</summary>
    private void OnDepartmentChanged()
    {
        if (_users.Me is null) return;
        if (_users.IsName(Report.Proposer) && !_users.NamesOf(Report.Department).Contains(Report.Proposer)) Report.Proposer = "";
        RefreshProposerNames();
    }
}
