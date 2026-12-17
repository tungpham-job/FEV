Imports System.Drawing
Imports System.Windows.Forms

Namespace Forms

    ''' <summary>
    ''' Khung bọc một khung vẽ của Preview (lưới ô, khung UserForm, khung hình) để phóng to bằng Ctrl + lăn chuột (v1.55.0).
    ''' Zoom = 1 thì khung vẽ phủ kín như cũ. Zoom khác 1 thì khung vẽ có kích thước bằng khung bọc nhân Zoom và khung bọc hiện thanh cuộn;
    ''' khung vẽ tự tính lại tỉ lệ theo kích thước mới (như khi kéo to cửa sổ) và tự nhân cỡ chữ theo thuộc tính UserZoom của nó.
    ''' </summary>
    Friend NotInheritable Class PvZoomHost
        Inherits ScrollableControl

        Public Event Scrolled As EventHandler

        Private ReadOnly _child As Control
        Private _zoom As Single = 1.0F
        Private _syncing As Boolean

        Public Sub New(child As Control)
            _child = child
            Dock = DockStyle.Fill
            BackColor = child.BackColor
            child.Dock = DockStyle.Fill
            Controls.Add(child)
        End Sub

        Public ReadOnly Property Child As Control
            Get
                Return _child
            End Get
        End Property

        Public Property Zoom As Single
            Get
                Return _zoom
            End Get
            Set(value As Single)
                _zoom = value
                Relayout()
            End Set
        End Property

        ''' <summary>Vị trí cuộn hiện tại (số dương, tính từ góc trên trái).</summary>
        Public ReadOnly Property Offset As Point
            Get
                Return New Point(-AutoScrollPosition.X, -AutoScrollPosition.Y)
            End Get
        End Property

        Private Function IsFit() As Boolean
            Return Math.Abs(_zoom - 1.0F) < 0.001F
        End Function

        Private Sub Relayout()
            If IsFit() Then
                AutoScrollPosition = New Point(0, 0)
                AutoScrollMinSize = Size.Empty
                AutoScroll = False
                _child.Dock = DockStyle.Fill
            Else
                _child.Dock = DockStyle.None
                AutoScroll = True
                Dim sz As New Size(Math.Max(40, CInt(Width * _zoom)), Math.Max(40, CInt(Height * _zoom)))
                _child.SetBounds(-Offset.X, -Offset.Y, sz.Width, sz.Height)
                AutoScrollMinSize = sz
            End If
            _child.Invalidate()
        End Sub

        Protected Overrides Sub OnResize(e As EventArgs)
            MyBase.OnResize(e)
            If Not IsFit() Then Relayout()
        End Sub

        Protected Overrides Sub OnScroll(se As ScrollEventArgs)
            MyBase.OnScroll(se)
            RaiseScrolled()
        End Sub

        Private Sub RaiseScrolled()
            If _syncing Then Return
            RaiseEvent Scrolled(Me, EventArgs.Empty)
        End Sub

        ''' <summary>Cuộn tới vị trí tuyệt đối (dùng để hai khung Cũ/Mới cuộn cùng nhau); không phát sự kiện Scrolled.</summary>
        Public Sub ScrollTo(p As Point)
            If IsFit() Then Return
            _syncing = True
            Try
                AutoScrollPosition = p
            Finally
                _syncing = False
            End Try
        End Sub

        ''' <summary>Cuộn bằng con lăn (delta > 0 là lên). Trả về True nếu khung đang phóng to và đã xử lý.</summary>
        Public Function WheelScroll(delta As Integer, horizontal As Boolean) As Boolean
            If IsFit() Then Return False
            Dim step0 As Integer = -Math.Sign(delta) * 60
            Dim o As Point = Offset
            If horizontal Then
                AutoScrollPosition = New Point(o.X + step0, o.Y)
            Else
                AutoScrollPosition = New Point(o.X, o.Y + step0)
            End If
            RaiseScrolled()
            Return True
        End Function
    End Class

End Namespace
