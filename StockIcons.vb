Imports System.Drawing
Imports System.Runtime.InteropServices

Public Class StockIcons

    <DllImport("shell32.dll", CharSet:=CharSet.Auto)>
    Private Shared Function ExtractIconEx(
        ByVal lpszFile As String,
        ByVal nIconIndex As Integer,
        ByRef phiconLarge As IntPtr,
        ByRef phiconSmall As IntPtr,
        ByVal nIcons As UInteger
    ) As UInteger
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Private Shared Function DestroyIcon(ByVal hIcon As IntPtr) As Boolean
    End Function

    Public Shared Function GetIconFromLib(ByVal file As String, ByVal index As Integer, Optional ByVal large As Boolean = False, Optional ByVal flipHorizontal As Boolean = False) As Bitmap
        Dim hLarge As IntPtr = IntPtr.Zero
        Dim hSmall As IntPtr = IntPtr.Zero

        ExtractIconEx(file, index, hLarge, hSmall, 1)

        Dim hTarget As IntPtr = If(large, hLarge, hSmall)
        Dim hOther As IntPtr = If(large, hSmall, hLarge)

        If hOther <> IntPtr.Zero Then DestroyIcon(hOther)

        If hTarget <> IntPtr.Zero Then
            Using ico As Icon = Icon.FromHandle(hTarget)
                Dim bmp As New Bitmap(ico.ToBitmap())
                DestroyIcon(hTarget)

                If flipHorizontal Then
                    bmp.RotateFlip(RotateFlipType.RotateNoneFlipX)
                End If

                Return bmp
            End Using
        End If

        Return Nothing
    End Function

End Class