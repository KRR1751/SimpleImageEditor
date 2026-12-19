Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.IO

' Shared image helpers for the tree, preview and editor forms.
Public Module ImagePreviewHelpers

    ' Loads a Bitmap without leaving the source file locked. Image.FromFile
    ' keeps a handle open for the lifetime of the Image, which makes saving
    ' back over the same frame fail with a GDI+ ExternalException.
    Public Function LoadBitmapUnlocked(path As String) As Bitmap
        If String.IsNullOrWhiteSpace(path) OrElse Not File.Exists(path) Then Return Nothing

        Try
            Using fs As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                Using img As Image = Image.FromStream(fs, False, False)
                    Return New Bitmap(img)
                End Using
            End Using
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    ' Same checkerboard style as Form1's canvas.
    Public Function CreateCheckerboard(width As Integer, height As Integer,
                                       Optional color1 As Color = Nothing,
                                       Optional color2 As Color = Nothing,
                                       Optional squareSize As Integer = 16) As Bitmap
        If width < 1 Then width = 1
        If height < 1 Then height = 1
        If squareSize < 1 Then squareSize = 16

        Dim c1 As Color = If(color1.IsEmpty, Color.LightGray, color1)
        Dim c2 As Color = If(color2.IsEmpty, Color.White, color2)

        Dim bmp As New Bitmap(width, height)
        Using g As Graphics = Graphics.FromImage(bmp)
            Using b1 As New SolidBrush(c1), b2 As New SolidBrush(c2)
                g.FillRectangle(b1, 0, 0, width, height)

                For y As Integer = 0 To height - 1 Step squareSize
                    For x As Integer = 0 To width - 1 Step squareSize
                        If ((x \ squareSize) + (y \ squareSize)) Mod 2 = 0 Then
                            g.FillRectangle(b2, x, y,
                                            Math.Min(squareSize, width - x),
                                            Math.Min(squareSize, height - y))
                        End If
                    Next
                Next
            End Using
        End Using

        Return bmp
    End Function

    ' Checkerboard background with the image zoomed to fit, like PictureBox Zoom.
    Public Function CreatePreviewImage(source As Image, width As Integer, height As Integer,
                                       color1 As Color, color2 As Color, squareSize As Integer) As Bitmap
        Dim bmp As Bitmap = CreateCheckerboard(width, height, color1, color2, squareSize)

        If source IsNot Nothing AndAlso source.Width > 0 AndAlso source.Height > 0 Then
            Dim scale As Single = Math.Min(CSng(width) / CSng(source.Width), CSng(height) / CSng(source.Height))
            Dim drawWidth As Integer = Math.Max(1, CInt(Math.Floor(source.Width * scale)))
            Dim drawHeight As Integer = Math.Max(1, CInt(Math.Floor(source.Height * scale)))

            Using g As Graphics = Graphics.FromImage(bmp)
                g.InterpolationMode = InterpolationMode.NearestNeighbor
                g.PixelOffsetMode = PixelOffsetMode.Half
                g.DrawImage(source, (width - drawWidth) \ 2, (height - drawHeight) \ 2, drawWidth, drawHeight)
            End Using
        End If

        Return bmp
    End Function

    ' Thumbnail with a checkerboard background (like the editor canvas) so
    ' transparent pixels are visible instead of just blending into the item.
    Public Function CreateThumbnail(source As Image, size As Integer) As Bitmap
        If size < 1 Then size = 1

        Dim c1 As Color = Color.LightGray
        Dim c2 As Color = Color.White
        Dim square As Integer = 16
        GetCheckerSettings(c1, c2, square)

        Dim bmp As Bitmap = CreateCheckerboard(size, size, c1, c2, square)
        Using g As Graphics = Graphics.FromImage(bmp)
            If source IsNot Nothing AndAlso source.Width > 0 AndAlso source.Height > 0 Then
                Dim scale As Single = Math.Min(CSng(size) / CSng(source.Width), CSng(size) / CSng(source.Height))
                Dim drawWidth As Integer = Math.Max(1, CInt(Math.Floor(source.Width * scale)))
                Dim drawHeight As Integer = Math.Max(1, CInt(Math.Floor(source.Height * scale)))

                g.InterpolationMode = InterpolationMode.NearestNeighbor
                g.PixelOffsetMode = PixelOffsetMode.Half
                g.DrawImage(source, (size - drawWidth) \ 2, (size - drawHeight) \ 2, drawWidth, drawHeight)
            End If
        End Using

        Return bmp
    End Function

    ' Uses the checker colours currently chosen in Form1, with safe defaults.
    Public Sub GetCheckerSettings(ByRef color1 As Color, ByRef color2 As Color, ByRef squareSize As Integer)
        color1 = Color.LightGray
        color2 = Color.White
        squareSize = 16

        For Each f As Form In Application.OpenForms
            If TypeOf f Is Form1 Then
                Dim editor As Form1 = DirectCast(f, Form1)
                color1 = editor.CheckerColor1
                color2 = editor.CheckerColor2
                squareSize = editor.CheckerSize
                Exit For
            End If
        Next
    End Sub
End Module
