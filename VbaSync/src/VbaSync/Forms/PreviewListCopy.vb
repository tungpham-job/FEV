Imports System.Drawing
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    ''' <summary>
    ''' Sao chép chữ trong ListView của các cửa sổ Preview (v1.57.6). ListView không cho bôi chọn chữ trong ô, nên thay bằng:
    ''' Ctrl+C chép ô vừa bấm (chưa bấm ô nào thì chép dòng đang chọn), Ctrl+Shift+C chép cả dòng, chuột phải: Sao chép ô / dòng / cả bảng (cột cách nhau bằng Tab để dán vào Excel).
    ''' </summary>
    Friend Module PvListCopy

        Private NotInheritable Class CellRef
            Public Item As ListViewItem
            Public Col As Integer
        End Class

        Private ReadOnly _last As New Runtime.CompilerServices.ConditionalWeakTable(Of ListView, CellRef)()

        Public Sub Attach(lv As ListView)
            AddHandler lv.MouseDown, Sub(s As Object, e As MouseEventArgs) Remember(lv, e)
            AddHandler lv.KeyDown, Sub(s As Object, e As KeyEventArgs)
                                       If e.Control AndAlso e.KeyCode = Keys.C Then
                                           If e.Shift Then CopyRow(lv) Else CopyCell(lv)
                                           e.Handled = True
                                           e.SuppressKeyPress = True
                                       End If
                                   End Sub
            AddHandler lv.MouseUp, Sub(s As Object, e As MouseEventArgs)
                                       If e.Button = MouseButtons.Right Then ShowMenu(lv, e.Location)
                                   End Sub
        End Sub

        Private Sub Remember(lv As ListView, e As MouseEventArgs)
            Dim info As ListViewHitTestInfo = lv.HitTest(e.Location)
            _last.Remove(lv)
            If info.Item Is Nothing Then Return
            Dim col As Integer = 0
            If info.SubItem IsNot Nothing Then col = Math.Max(0, info.Item.SubItems.IndexOf(info.SubItem))
            _last.Add(lv, New CellRef With {.Item = info.Item, .Col = col})
        End Sub

        Private Function Current(lv As ListView) As CellRef
            Dim r As CellRef = Nothing
            If _last.TryGetValue(lv, r) AndAlso r.Item.ListView Is lv Then Return r
            If lv.SelectedItems.Count > 0 Then Return New CellRef With {.Item = lv.SelectedItems(0), .Col = 0}
            Return Nothing
        End Function

        Private Sub Put(text As String)
            If text Is Nothing OrElse text.Length = 0 Then Return
            Try
                Clipboard.SetDataObject(text, True, 5, 100)
            Catch ex As Exception
                AppData.Log("Preview copy failed: " & ex.Message)
            End Try
        End Sub

        Private Function RowText(it As ListViewItem) As String
            Return String.Join(vbTab, it.SubItems.Cast(Of ListViewItem.ListViewSubItem).Select(Function(x) x.Text.Replace(vbTab, " ")))
        End Function

        Private Sub CopyCell(lv As ListView)
            Dim r As CellRef = Current(lv)
            If r Is Nothing Then Return
            If r.Col >= r.Item.SubItems.Count Then Return
            ' Ô đã bấm thì chép ô; chỉ có dòng chọn (không bấm ô) thì chép cả dòng
            If _last.TryGetValue(lv, Nothing) Then Put(r.Item.SubItems(r.Col).Text) Else Put(RowText(r.Item))
        End Sub

        Private Sub CopyRow(lv As ListView)
            Dim r As CellRef = Current(lv)
            If r IsNot Nothing Then Put(RowText(r.Item))
        End Sub

        Private Sub CopyAll(lv As ListView)
            Dim sb As New System.Text.StringBuilder()
            sb.AppendLine(String.Join(vbTab, lv.Columns.Cast(Of ColumnHeader).Select(Function(c) c.Text)))
            For Each it As ListViewItem In lv.Items
                sb.AppendLine(RowText(it))
            Next
            Put(sb.ToString())
        End Sub

        Private Sub ShowMenu(lv As ListView, pt As Point)
            Dim r As CellRef = Current(lv)
            Dim menu As New ContextMenuStrip() With {.Font = New Font(Loc.FontName, 9.75F)}
            Dim miCell As New ToolStripMenuItem(Loc.T("Sao chép ô")) With {.Enabled = r IsNot Nothing, .ShortcutKeyDisplayString = "Ctrl+C"}
            Dim miRow As New ToolStripMenuItem(Loc.T("Sao chép dòng")) With {.Enabled = r IsNot Nothing, .ShortcutKeyDisplayString = "Ctrl+Shift+C"}
            Dim miAll As New ToolStripMenuItem(Loc.T("Sao chép cả bảng")) With {.Enabled = lv.Items.Count > 0}
            AddHandler miCell.Click, Sub() CopyCell(lv)
            AddHandler miRow.Click, Sub() CopyRow(lv)
            AddHandler miAll.Click, Sub() CopyAll(lv)
            menu.Items.Add(miCell)
            menu.Items.Add(miRow)
            menu.Items.Add(miAll)
            Palette.SkinMenu(menu)
            menu.Show(lv, pt)
        End Sub
    End Module

End Namespace