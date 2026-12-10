Imports System.Drawing
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    Public Class RestoreForm
        Inherits Form

        Private ReadOnly _list As New ListView()
        Private ReadOnly _detail As New TextBox()
        Private ReadOnly _ok As RoundButton

        Public Property Selected As BackupInfo

        Public Sub New(backups As List(Of BackupInfo))
            Text = "Khôi phục backup"
            Icon = AppIcon.Load()
            AutoScaleMode = AutoScaleMode.None
            Font = New Font(Loc.FontName, 9.75F)
            BackColor = Palette.Bg
            ForeColor = Palette.Ink
            FormBorderStyle = FormBorderStyle.FixedDialog
            MaximizeBox = False
            MinimizeBox = False
            ShowInTaskbar = False
            StartPosition = FormStartPosition.CenterParent
            Palette.Skin(Me)
            ClientSize = New Size(760, 480)

            Dim title As New Label() With {
                .Text = "Chọn bản backup để khôi phục", .AutoSize = True, .Location = New Point(22, 18),
                .Font = New Font(Loc.FontName, 12.0F, FontStyle.Bold)
            }

            _list.View = View.Details
            _list.BackColor = Palette.Surface
            _list.ForeColor = Palette.Ink
            _list.FullRowSelect = True
            _list.MultiSelect = False
            _list.HideSelection = False
            _list.Location = New Point(22, 54)
            _list.Size = New Size(716, 250)
            _list.Columns.Add("Thời điểm", 124)
            _list.Columns.Add("Lý do", 66)
            _list.Columns.Add("Ghi chú / Nội dung", 236)
            _list.Columns.Add("Kết quả", 178)
            _list.Columns.Add("Kích thước", 80, HorizontalAlignment.Right)
            _list.OwnerDraw = False
            For Each b As BackupInfo In backups
                Dim s As BackupSummaryInfo = b.Summary
                Dim it As New ListViewItem(b.Time.ToString("yyyy-MM-dd HH:mm")) With {.Tag = b, .UseItemStyleForSubItems = False}
                Dim reason As String = If(Not s.Exists, "", If(s.IsSafety, "An toàn", "Import"))
                it.SubItems.Add(Loc.T(reason)).ForeColor = If(s.IsSafety, Palette.Blue, Palette.Orange)
                it.SubItems.Add(If(s.Exists, ContentText(s), Loc.T("(chưa có summary)")))
                Dim res As ListViewItem.ListViewSubItem = it.SubItems.Add(ResultText(s))
                res.ForeColor = If(s.Result.StartsWith("Thành công", StringComparison.Ordinal), Palette.Green,
                                   If(s.Result.StartsWith("Lỗi", StringComparison.Ordinal) OrElse s.Result.StartsWith("Hủy", StringComparison.Ordinal), Palette.MsgRed, Palette.Muted))
                it.SubItems.Add((b.SizeBytes \ 1024).ToString("N0") & " KB")
                If Not s.Exists Then it.SubItems(2).ForeColor = Palette.Muted
                _list.Items.Add(it)
            Next
            AddHandler _list.SelectedIndexChanged, Sub() ShowDetail()

            _detail.Multiline = True
            _detail.ReadOnly = True
            _detail.ScrollBars = ScrollBars.Vertical
            _detail.BorderStyle = BorderStyle.FixedSingle
            _detail.BackColor = Palette.Surface
            _detail.ForeColor = Palette.Ink
            _detail.Font = New Font("Consolas", 9.5F)
            _detail.Location = New Point(22, 314)
            _detail.Size = New Size(716, 100)

            If _list.Items.Count > 0 Then _list.Items(0).Selected = True

            _ok = New RoundButton() With {.Text = "Khôi phục", .Kind = ButtonKind.Orange, .BoldText = True, .Size = New Size(120, 34)}
            Dim cancel As New RoundButton() With {.Text = "Hủy", .Size = New Size(100, 34)}
            _ok.Location = New Point(ClientSize.Width - 22 - 100 - 12 - 120, 428)
            cancel.Location = New Point(ClientSize.Width - 22 - 100, 428)

            AddHandler _ok.Click, Sub() Accept()
            AddHandler cancel.Click, Sub() DialogResult = DialogResult.Cancel
            AddHandler _list.DoubleClick, Sub() Accept()
            Controls.AddRange(New Control() {title, _list, _detail, _ok, cancel})
            Loc.Apply(Me)
            For Each col As ColumnHeader In _list.Columns
                col.Text = Loc.T(col.Text)
            Next
        End Sub

        ''' <summary>Cột Ghi chú / Nội dung: ghi chú (kèm số file) nếu có, không thì liệt kê vài file đầu.</summary>
        Private Shared Function ContentText(s As BackupSummaryInfo) As String
            Dim n As Integer = s.Items.Count
            If s.Note.Length > 0 Then Return s.Note & If(n > 0, "  (" & n & " " & Loc.T("file") & ")", "")
            If n = 0 Then Return ""
            Dim names As IEnumerable(Of String) = s.Items.Take(3).Select(Function(x) x.Substring(0, x.LastIndexOf(" (", StringComparison.Ordinal)))
            Return n & " " & Loc.T("file") & ": " & String.Join(", ", names) & If(n > 3, ", ...", "")
        End Function

        Private Shared Function ResultText(s As BackupSummaryInfo) As String
            If Not s.Exists OrElse s.IsSafety Then Return If(s.Exists, "—", "")
            Return If(s.Result.Length > 0, Loc.T(s.Result), "")
        End Function

        Private Sub ShowDetail()
            If _list.SelectedItems.Count = 0 Then
                _detail.Text = ""
                Return
            End If
            Dim b As BackupInfo = DirectCast(_list.SelectedItems(0).Tag, BackupInfo)
            Dim s As BackupSummaryInfo = b.Summary
            If Not s.Exists Then
                _detail.Text = Loc.T("Bản backup này chưa có summary.txt")
                Return
            End If
            Dim sb As New System.Text.StringBuilder()
            sb.Append(Loc.T("Lý do") & ": " & Loc.T(If(s.IsSafety, "An toàn", "Import")))
            If s.Note.Length > 0 Then sb.Append("   |   " & Loc.T("Ghi chú") & ": " & s.Note)
            sb.AppendLine()
            If s.Items.Count > 0 Then sb.AppendLine(Loc.T("Nội dung") & ": " & String.Join(", ", s.Items))
            If s.Result.Length > 0 Then sb.AppendLine(Loc.T("Kết quả") & ": " & Loc.T(s.Result))
            _detail.Text = sb.ToString().TrimEnd()
        End Sub

        Private Sub Accept()
            If _list.SelectedItems.Count = 0 Then Return
            Selected = DirectCast(_list.SelectedItems(0).Tag, BackupInfo)
            DialogResult = DialogResult.OK
        End Sub
    End Class

End Namespace
