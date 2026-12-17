Imports System.Drawing
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core
Imports VbaSync.Hosts

Namespace Forms

    ''' <summary>Danh sách đầy đủ Reference của project VBA (trạng thái, phiên bản, đường dẫn) khi có Reference MISSING; chọn Hủy hoặc Tiếp tục (v1.59.0).</summary>
    Friend NotInheritable Class RefsDialog
        Inherits Form

        Private Const ClientW As Integer = 780
        Private ReadOnly _refs As List(Of RefInfo)

        Public Sub New(refs As List(Of RefInfo), missingCount As Integer, forImport As Boolean)
            _refs = refs
            Text = Loc.T("Reference của project VBA")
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

            Dim head As New Label() With {
                .Text = Loc.T("Project VBA có {0} Reference bị thiếu (MISSING)").Replace("{0}", missingCount.ToString()),
                .AutoSize = False, .Location = New Point(24, 20), .Size = New Size(ClientW - 48, 26), .BackColor = Palette.Surface,
                .Font = New Font(Loc.FontName, 11.5F, FontStyle.Bold)
            }
            Dim sub1 As New Label() With {
                .Text = Loc.T(If(forImport, "Import vẫn chạy được, nhưng code dùng reference này sẽ báo lỗi khi compile.", "Export vẫn chạy được. Hãy sửa reference trong VBA IDE (Tools > References) trước khi import.")),
                .AutoSize = False, .Location = New Point(24, 48), .Size = New Size(ClientW - 48, 22), .BackColor = Palette.Surface, .ForeColor = Palette.Muted
            }
            Dim lv As New ListView() With {
                .View = View.Details, .FullRowSelect = True, .GridLines = True, .HideSelection = False,
                .Location = New Point(24, 78), .Size = New Size(ClientW - 48, 280), .BackColor = Palette.Surface, .ForeColor = Palette.Ink
            }
            lv.Columns.Add(Loc.T("Trạng thái"), 90)
            lv.Columns.Add(Loc.T("Tên"), 140)
            lv.Columns.Add(Loc.T("Mô tả"), 190)
            lv.Columns.Add(Loc.T("Phiên bản"), 70)
            lv.Columns.Add(Loc.T("Đường dẫn"), ClientW - 48 - 90 - 140 - 190 - 70 - 22)
            For Each r As RefInfo In refs
                Dim it As New ListViewItem(New String() {If(r.Broken, "MISSING", "OK"), r.Name, r.Description, r.Version, r.Path})
                If r.Broken Then it.ForeColor = ColorTranslator.FromHtml("#D03030") : it.Font = New Font(Font, FontStyle.Bold)
                lv.Items.Add(it)
            Next
            Controls.AddRange(New Control() {head, sub1, lv})

            Dim barTop As Integer = 78 + 280 + 20
            Dim bar As New Panel() With {.Location = New Point(0, barTop), .Size = New Size(ClientW, 64), .BackColor = Palette.Bg}
            Controls.Add(bar)
            ClientSize = New Size(ClientW, barTop + 64)

            Dim copy As New RoundButton() With {.Text = Loc.T("Sao chép danh sách"), .Kind = ButtonKind.Normal, .Size = New Size(170, 34), .Location = New Point(24, 15)}
            Dim cancel As New RoundButton() With {.Text = Loc.T(If(forImport, "Hủy import", "Hủy export")), .Kind = ButtonKind.Green, .BoldText = True, .Size = New Size(140, 34)}
            Dim go As New RoundButton() With {.Text = Loc.T(If(forImport, "Tiếp tục import", "Tiếp tục export")), .Kind = ButtonKind.Amber, .Size = New Size(160, 34)}
            go.Location = New Point(ClientW - 24 - 160, 15)
            cancel.Location = New Point(go.Left - 10 - 140, 15)
            bar.Controls.AddRange(New Control() {copy, cancel, go})
            AddHandler copy.Click, Sub() CopyList()
            AddHandler cancel.Click, Sub() DialogResult = DialogResult.No
            AddHandler go.Click, Sub() DialogResult = DialogResult.Yes
        End Sub

        Private Sub CopyList()
            Dim sb As New System.Text.StringBuilder()
            For Each r As RefInfo In _refs
                sb.AppendLine(String.Join(vbTab, New String() {If(r.Broken, "MISSING", "OK"), r.Name, r.Description, r.Version, r.Path}))
            Next
            Try
                Clipboard.SetDataObject(sb.ToString(), True, 5, 100)
            Catch
            End Try
        End Sub

        ' Enter và Esc đều chọn phương án an toàn là Hủy
        Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
            If keyData = Keys.Enter OrElse keyData = Keys.Escape Then
                DialogResult = DialogResult.No
                Return True
            End If
            Return MyBase.ProcessCmdKey(msg, keyData)
        End Function
    End Class

    ''' <summary>Import mà compile báo lỗi: hiện lỗi, vị trí, dòng code; mặc định Hủy import (chưa ghi vào file VBA). Có nút mở file code tương ứng trong thư mục code (v1.59.0).</summary>
    Friend NotInheritable Class CompileErrorDialog
        Inherits Form

        Private Const ClientW As Integer = 640
        Private ReadOnly _dir As String
        Private ReadOnly _compile As CompileResult
        Private ReadOnly _chk As CheckBox

        ''' <summary>Giá trị ô tick "Luôn hủy khi compile lỗi" lúc đóng hộp thoại.</summary>
        Public ReadOnly Property AlwaysCancel As Boolean
            Get
                Return _chk.Checked
            End Get
        End Property

        Public Sub New(compile As CompileResult, dir As String)
            _compile = compile
            _dir = dir
            Text = Loc.T("Compile có lỗi")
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

            Dim pic As New PictureBox() With {.Image = SystemIcons.Warning.ToBitmap(), .SizeMode = PictureBoxSizeMode.CenterImage, .Location = New Point(24, 20), .Size = New Size(32, 32), .BackColor = Palette.Surface}
            Dim head As New Label() With {
                .Text = Loc.T("VBA báo lỗi khi compile, file VBA chưa bị ghi"), .AutoSize = False, .Location = New Point(68, 20), .Size = New Size(ClientW - 92, 32),
                .TextAlign = ContentAlignment.MiddleLeft, .BackColor = Palette.Surface, .Font = New Font(Loc.FontName, 11.5F, FontStyle.Bold)
            }
            Dim body As String = compile.Message
            If compile.CompName.Length > 0 Then
                body &= vbCrLf & vbCrLf & Loc.T("Vị trí") & ": " & compile.CompName & ", " & Loc.T("dòng") & " " & compile.CompLine
                If compile.CodeLine.Length > 0 Then body &= vbCrLf & "  " & compile.CodeLine
            ElseIf compile.Location.Length > 0 Then
                body &= vbCrLf & vbCrLf & Loc.T("Vị trí") & ": " & compile.Location
            End If
            Dim tb As New TextBox() With {
                .Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical, .Text = body.Replace(vbCrLf, vbLf).Replace(vbLf, vbCrLf),
                .Location = New Point(24, 64), .Size = New Size(ClientW - 48, 150), .BackColor = If(Palette.IsDark, Palette.Bg, Palette.Surface), .ForeColor = Palette.Ink,
                .BorderStyle = BorderStyle.FixedSingle
            }
            _chk = New CheckBox() With {
                .Text = Loc.T("Luôn hủy import khi compile lỗi (bỏ tick: ghi file rồi mới báo)"), .AutoSize = True, .Checked = AppSettings.Current.ImportCancelOnCompileError,
                .Location = New Point(24, 226), .BackColor = Palette.Surface
            }
            Controls.AddRange(New Control() {pic, head, tb, _chk})
            AddHandler Shown, Sub() tb.Select(0, 0)

            Dim barTop As Integer = 262
            Dim bar As New Panel() With {.Location = New Point(0, barTop), .Size = New Size(ClientW, 64), .BackColor = Palette.Bg}
            Controls.Add(bar)
            ClientSize = New Size(ClientW, barTop + 64)

            Dim openB As New RoundButton() With {.Text = Loc.T("Mở file code"), .Kind = ButtonKind.Normal, .Size = New Size(140, 34), .Location = New Point(24, 15)}
            Dim cancel As New RoundButton() With {.Text = Loc.T("Hủy import"), .Kind = ButtonKind.Green, .BoldText = True, .Size = New Size(130, 34)}
            Dim force As New RoundButton() With {.Text = Loc.T("Vẫn ghi file"), .Kind = ButtonKind.Amber, .Size = New Size(130, 34)}
            force.Location = New Point(ClientW - 24 - 130, 15)
            cancel.Location = New Point(force.Left - 10 - 130, 15)
            bar.Controls.AddRange(New Control() {openB, cancel, force})
            AddHandler openB.Click, Sub() OpenCode()
            AddHandler cancel.Click, Sub() DialogResult = DialogResult.No
            AddHandler force.Click, Sub() DialogResult = DialogResult.Yes
        End Sub

        Private Sub OpenCode()
            Try
                If _compile.CompName.Length > 0 Then
                    For Each ext As String In New String() {".bas", ".cls", ".frm"}
                        Dim p As String = IO.Path.Combine(_dir, _compile.CompName & ext)
                        If IO.File.Exists(p) Then
                            Process.Start(p)
                            Return
                        End If
                    Next
                End If
                Process.Start(_dir)
            Catch ex As Exception
                AppData.Log("Could not open the code file: " & ex.Message)
            End Try
        End Sub

        ' Enter và Esc đều chọn phương án an toàn là Hủy import
        Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
            If keyData = Keys.Enter OrElse keyData = Keys.Escape Then
                DialogResult = DialogResult.No
                Return True
            End If
            Return MyBase.ProcessCmdKey(msg, keyData)
        End Function
    End Class

End Namespace