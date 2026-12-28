using System.Globalization;
using System.Windows.Data;
using Fev.BugReport.Models;

namespace Fev.BugReport.Views;

/// <summary>Nối một nhóm nút chọn với một giá trị: nút sáng khi giá trị bằng tham số.</summary>
public sealed class EqualsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Equals(value, parameter);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? parameter : Binding.DoNothing;
}

/// <summary>Chữ theo loại mục. Tham số "chữ cho báo lỗi|chữ cho cải tiến".</summary>
public sealed class KindTextConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var texts = (parameter as string ?? "").Split('|');
        return value is ReportKind.Suggestion && texts.Length > 1 ? texts[1] : texts[0];
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class NotConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Tên hiển thị tiếng Việt của mức độ và trạng thái.</summary>
public sealed class LabelConverter : IValueConverter
{
    public static Severity[] Severities { get; } = Enum.GetValues<Severity>();
    public static BugStatus[] Statuses { get; } = Enum.GetValues<BugStatus>();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Labels.Of(value);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
