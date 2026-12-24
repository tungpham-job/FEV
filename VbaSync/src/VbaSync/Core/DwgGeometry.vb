Imports System.Drawing
Imports System.Globalization

Namespace Core

    ''' <summary>Một nét vẽ (đường gấp khúc, vùng tô hoặc dòng chữ) theo tọa độ model space, chỉ dùng để hiện hình.</summary>
    Friend NotInheritable Class DwgPrim
        Public Points As PointF()
        Public Fill As Boolean
        Public Text As String
        Public Height As Single
        Public Angle As Single
        ''' <summary>0 trái, 1 giữa, 2 phải.</summary>
        Public HAlign As Integer
        ''' <summary>0 đường chân chữ, 1 giữa, 2 đỉnh.</summary>
        Public VAlign As Integer
        ''' <summary>Hệ số bề ngang của chữ (mã 41 của TEXT).</summary>
        Public WidthFactor As Single = 1
        ''' <summary>Chữ canh Fit/Aligned: chiều dài phải vừa đúng (đơn vị bản vẽ); 0 = chữ thường.</summary>
        Public FitWidth As Single
        ''' <summary>Aligned: co giãn cả chiều cao theo chiều dài; Fit: chỉ bề ngang.</summary>
        Public Uniform As Boolean
    End Class

    ''' <summary>Phép biến đổi phẳng: x' = A·x + C·y + E, y' = B·x + D·y + F.</summary>
    Friend Structure DwgXf
        Public A, B, C, D, E, F As Double

        Public Shared ReadOnly Property Identity As DwgXf
            Get
                Return New DwgXf With {.A = 1, .D = 1}
            End Get
        End Property

        Public Function Apply(x As Double, y As Double) As PointF
            Return New PointF(CSng(A * x + C * y + E), CSng(B * x + D * y + F))
        End Function

        ''' <summary>Áp inner trước rồi tới phép này.</summary>
        Public Function Compose(inner As DwgXf) As DwgXf
            Return New DwgXf With {
                .A = A * inner.A + C * inner.B, .B = B * inner.A + D * inner.B,
                .C = A * inner.C + C * inner.D, .D = B * inner.C + D * inner.D,
                .E = A * inner.E + C * inner.F + E, .F = B * inner.E + D * inner.F + F}
        End Function

        Public Shared Function Insert(x As Double, y As Double, sx As Double, sy As Double, degrees As Double, baseX As Double, baseY As Double) As DwgXf
            Dim r As Double = degrees * Math.PI / 180
            Dim cs As Double = Math.Cos(r), sn As Double = Math.Sin(r)
            Dim m As New DwgXf With {.A = cs * sx, .B = sn * sx, .C = -sn * sy, .D = cs * sy}
            m.E = x - (m.A * baseX + m.C * baseY)
            m.F = y - (m.B * baseX + m.D * baseY)
            Return m
        End Function

        Public ReadOnly Property Scale As Double
            Get
                Return Math.Sqrt(C * C + D * D)
            End Get
        End Property

        Public ReadOnly Property Rotation As Double
            Get
                Return Math.Atan2(B, A) * 180 / Math.PI
            End Get
        End Property
    End Structure

End Namespace
