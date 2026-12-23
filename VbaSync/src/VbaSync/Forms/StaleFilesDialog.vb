Imports System.Drawing
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    ''' <summary>
    ''' Hỏi trước khi Export: thư mục code còn file .bas/.cls/.frm không thuộc project VBA vừa đọc.
    ''' Nhóm "đã export trước đây" tick sẵn để xóa; nhóm "chưa từng export" (có thể file mới tạo để import) không tick.
    ''' File bị xóa được chuyển vào Thùng rác.
    ''' </summary>
    Public NotInheritable Class StaleFilesDialog
        Inherits Form

        Public Enum Choice
            Cancel
            ExportKeep
            ExportDelete
        End Enum

        Private Const ClientW As Integer = 620
        Private Const RowH As Integer = 30
        Private Const MaxListH As Integer = 150

        Private ReadOnly _items As New List(Of KeyValuePair(Of CheckBox, ExportService.StaleFile))
        Private _btnDelete As RoundButton

        Public Property Result As Choice = Choice.Cancel

        Public Function TickedFiles() As List(Of ExportService.StaleFile)
            Return _items.Where(Function(kv) kv.Key.Checked).Select(Function(kv) kv.Value).ToList()
        End Function

        Public Sub New(dirName As String, stale As List(Of ExportService.StaleFile))
            Text = Loc.T("Dọn file thừa trước khi export")
            Icon = AppIcon.Load()
            AutoScaleMode = AutoScaleMode.None
            Font = New Font(Loc.FontName, 9.75F)
            BackColor = Palette.Surface
            ForeColor = Palette.Ink
            FormBorderStyle = FormBorderStyle.FixedDialog
            MaximizeBox = False
            MinimizeBox = False
            ShowInTaskbar = False
            StartPosition = FormStartPosition.CenterParent
            Palette.Skin(Me)
            KeyPreview = True

            Dim y As Integer = 24
            Dim pic As New PictureBox() With {
                .Image = SystemIcons.Warning.ToBitmap(), .SizeMode = PictureBoxSizeMode.CenterImage,
                .Location = New Point(24, y), .Size = New Size(32, 32), .BackColor = Palette.Surface
            }
            Controls.Add(pic)
            Dim head As New Label() With {
                .Text = Loc.T("Thư mục code còn " & stale.Count & " file không thuộc project VBA hiện tại"),
                .AutoSize = False, .Location = New Point(68, y), .Size = New Size(ClientW - 68 - 24, 32),
                .TextAlign = ContentAlignment.MiddleLeft, .BackColor = Palette.Surface,
                .Font = New Font(Loc.FontName, 11.5F, FontStyle.Bold)
            }
            Controls.Add(head)
            y += 44

            ' Tên thư mục code nằm riêng một dòng (cắt giữa bằng "…" nếu dài); câu mô tả cố định hai dòng
            Dim dirPrefix As String = Loc.T("Thư mục code: {0}").Replace("{0}", "")
            Dim dirLine As New Label() With {
                .Text = Loc.T("Thư mục code: {0}").Replace("{0}", TextFit.MidEllipsis(dirName, Font, ClientW - 48 - 6, dirPrefix)),
                .AutoSize = False, .Location = New Point(24, y), .Size = New Size(ClientW - 48, 22), .BackColor = Palette.Surface,
                .Font = New Font(Loc.FontName, 9.75F, FontStyle.Bold)
            }
            Dim dirTip As New ToolTip()
            TipFont.Apply(dirTip)
            dirTip.SetToolTip(dirLine, dirName)
            Controls.Add(dirLine)
            Dim intro As New Label() With {
                .Text = Loc.T("Chọn file cần xóa để thư mục code chỉ chứa code của lần export này. File bị xóa được chuyển vào Thùng rác."),
                .AutoSize = False, .Location = New Point(24, y + 24), .Size = New Size(ClientW - 48, 40), .BackColor = Palette.Surface
            }
            Controls.Add(intro)
            y += 72

            Dim groupA As List(Of ExportService.StaleFile) = stale.Where(Function(s) s.WasExported).ToList()
            Dim groupB As List(Of ExportService.StaleFile) = stale.Where(Function(s) Not s.WasExported).ToList()
            If groupA.Count > 0 Then y = AddGroup(y, "Đã export trước đây, nay không còn trong project", "đề xuất xóa", groupA, True)
            If groupB.Count > 0 Then y = AddGroup(y, "Chưa từng export, có thể bạn mới tạo để Import", "giữ nguyên", groupB, False)

            Dim keepNote As New Label() With {
                .Text = Loc.T("Luôn giữ nguyên: thư mục .vbasync_backup, .vbasync_base, manifest và mọi file không phải .bas .cls .frm .frx"),
                .AutoSize = False, .Location = New Point(24, y + 6), .Size = New Size(ClientW - 48, 36),
                .ForeColor = Palette.Muted, .BackColor = Palette.Surface, .Font = New Font(Loc.FontName, 9.0F)
            }
            Controls.Add(keepNote)
            y += 54

            Dim bar As New Panel() With {.Location = New Point(0, y), .Size = New Size(ClientW, 64), .BackColor = Palette.Bg}
            Controls.Add(bar)
            ClientSize = New Size(ClientW, y + 64)

            _btnDelete = NewButton("Export (Xóa file)", ButtonKind.Green, 160, True)
            Dim keep As RoundButton = NewButton("Export (Không xóa file)", ButtonKind.Amber, 196, True)
            Dim cancel As RoundButton = NewButton("Hủy", ButtonKind.Normal, 96, False)
            _btnDelete.Location = New Point(24, 15)
            keep.Location = New Point(24 + 160 + 10, 15)
            cancel.Location = New Point(24 + 160 + 10 + 196 + 10, 15)
            bar.Controls.AddRange(New Control() {_btnDelete, keep, cancel})
            AddHandler _btnDelete.Click, Sub()
                                             Result = Choice.ExportDelete
                                             DialogResult = DialogResult.OK
                                         End Sub
            AddHandler keep.Click, Sub()
                                       Result = Choice.ExportKeep
                                       DialogResult = DialogResult.OK
                                   End Sub
            AddHandler cancel.Click, Sub()
                                         Result = Choice.Cancel
                                         DialogResult = DialogResult.Cancel
                                     End Sub
            UpdateDeleteButton()
        End Sub

        Private Shared Function NewButton(text As String, kind As ButtonKind, width As Integer, bold As Boolean) As RoundButton
            Return New RoundButton() With {.Text = Loc.T(text), .Kind = kind, .BoldText = bold, .Size = New Size(width, 34)}
        End Function

        Private Function AddGroup(y As Integer, title As String, tag As String, files As List(Of ExportService.StaleFile), ticked As Boolean) As Integer
            Dim cap As New Label() With {
                .Text = Loc.T(title), .AutoSize = True, .Location = New Point(24, y), .BackColor = Palette.Surface,
                .Font = New Font(Loc.FontName, 9.75F, FontStyle.Bold)
            }
            Controls.Add(cap)
            Dim badge As New Label() With {
                .Text = Loc.T(tag), .AutoSize = True, .BackColor = If(ticked, Palette.BadgeGreenBack, Palette.BadgeAmberBack),
                .ForeColor = If(ticked, Palette.BadgeGreenFore, Palette.BadgeAmberFore), .Padding = New Padding(6, 1, 6, 1),
                .Font = New Font(Loc.FontName, 8.5F, FontStyle.Bold)
            }
            badge.Location = New Point(cap.Right + 8, y)
            Controls.Add(badge)
            y += 24

            Dim listH As Integer = Math.Min(files.Count * RowH, MaxListH)
            Dim box As New Panel() With {
                .Location = New Point(24, y), .Size = New Size(ClientW - 48, listH + 2), .BackColor = Palette.Surface,
                .BorderStyle = BorderStyle.FixedSingle, .AutoScroll = files.Count * RowH > MaxListH
            }
            Dim rowY As Integer = 0
            For Each f As ExportService.StaleFile In files
                Dim label As String = f.Name & If(f.Extra.Count > 0, "  +  " & String.Join(", ", f.Extra), "")
                Dim cb As New CheckBox() With {
                    .Text = label, .AutoSize = False, .Checked = ticked, .Location = New Point(8, rowY),
                    .Size = New Size(ClientW - 48 - 250, RowH), .BackColor = Palette.Surface,
                    .Font = New Font(Loc.FontName, 9.75F)
                }
                AddHandler cb.CheckedChanged, Sub() UpdateDeleteButton()
                Dim info As New Label() With {
                    .Text = Loc.T(f.TypeName) & " · " & Loc.T(If(f.WasExported, "export", "sửa lúc")) & " " & f.Stamp,
                    .AutoSize = False, .TextAlign = ContentAlignment.MiddleRight, .ForeColor = Palette.Muted,
                    .Location = New Point(ClientW - 48 - 244, rowY), .Size = New Size(230, RowH), .BackColor = Palette.Surface
                }
                box.Controls.Add(cb)
                box.Controls.Add(info)
                _items.Add(New KeyValuePair(Of CheckBox, ExportService.StaleFile)(cb, f))
                rowY += RowH
            Next
            Controls.Add(box)
            Return y + listH + 2 + 14
        End Function

        ' Không có file nào được tick thì nút Xóa mờ (chỉ còn Export không xóa)
        Private Sub UpdateDeleteButton()
            If _btnDelete Is Nothing Then Return
            _btnDelete.Enabled = _items.Any(Function(kv) kv.Key.Checked)
        End Sub

        Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
            If keyData = Keys.Escape Then
                Result = Choice.Cancel
                DialogResult = DialogResult.Cancel
                Return True
            End If
            Return MyBase.ProcessCmdKey(msg, keyData)
        End Function
    End Class

End Namespace
