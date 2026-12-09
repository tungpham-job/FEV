Imports System.Drawing
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    Public Class RestoreForm
        Inherits Form

        Private ReadOnly _list As New ListView()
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
            ClientSize = New Size(560, 380)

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
            _list.Size = New Size(516, 252)
            _list.Columns.Add("Thời điểm", 160)
            _list.Columns.Add("File", 230)
            _list.Columns.Add("Kích thước", 100, HorizontalAlignment.Right)
            For Each b As BackupInfo In backups
                Dim it As New ListViewItem(b.Time.ToString("yyyy-MM-dd HH:mm:ss")) With {.Tag = b}
                it.SubItems.Add(b.FileName)
                it.SubItems.Add((b.SizeBytes \ 1024).ToString("N0") & " KB")
                _list.Items.Add(it)
            Next
            If _list.Items.Count > 0 Then _list.Items(0).Selected = True

            _ok = New RoundButton() With {.Text = "Khôi phục", .Kind = ButtonKind.Orange, .BoldText = True, .Size = New Size(120, 34)}
            Dim cancel As New RoundButton() With {.Text = "Hủy", .Size = New Size(100, 34)}
            _ok.Location = New Point(ClientSize.Width - 22 - 100 - 12 - 120, 328)
            cancel.Location = New Point(ClientSize.Width - 22 - 100, 328)

            AddHandler _ok.Click, Sub() Accept()
            AddHandler cancel.Click, Sub() DialogResult = DialogResult.Cancel
            AddHandler _list.DoubleClick, Sub() Accept()

            Controls.AddRange(New Control() {title, _list, _ok, cancel})
            Loc.Apply(Me)
            For Each col As ColumnHeader In _list.Columns
                col.Text = Loc.T(col.Text)
            Next
        End Sub

        Private Sub Accept()
            If _list.SelectedItems.Count = 0 Then Return
            Selected = DirectCast(_list.SelectedItems(0).Tag, BackupInfo)
            DialogResult = DialogResult.OK
        End Sub
    End Class

End Namespace
