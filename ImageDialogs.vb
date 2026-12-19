Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.Runtime.InteropServices
Imports System.Windows.Forms

' Dialogs for the Image menu live here. TransformDialogs.vb keeps the
' transform/resize dialogs; this file holds image effect dialogs.

Public Class GlowDialog
    Inherits RememberedDialog

    ' Values the caller reads after the dialog was accepted.
    Public Property GlowColor As Color = Color.FromArgb(80, 170, 255)
    Public Property GlowAlpha As Integer = 160
    Public Property GlowRadius As Integer = 12
    Public Property ApplyInside As Boolean = False

    Private btnPickColor As Button
    Private colorSwatch As Panel
    Private lblAlphaValue As Label
    Private lblRadiusValue As Label
    Private trkAlpha As TrackBar
    Private trkRadius As TrackBar
    Private chkInside As CheckBox

    Public Sub New()
        Me.Text = "Glow"
        Me.FormBorderStyle = FormBorderStyle.FixedDialog
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.StartPosition = FormStartPosition.CenterParent
        Me.ClientSize = New Size(330, 305)

        Dim lblColor As New Label() With {
            .Text = "Glow color:",
            .Location = New Point(12, 16),
            .AutoSize = True
        }

        btnPickColor = New Button() With {
            .Text = "Pick color...",
            .Location = New Point(88, 12),
            .Size = New Size(120, 26),
            .BackColor = GlowColor,
            .FlatStyle = FlatStyle.Flat,
            .UseVisualStyleBackColor = False
        }
        AddHandler btnPickColor.Click, AddressOf PickColor_Click

        ' Tiny square showing the colour currently selected for the glow.
        colorSwatch = New Panel() With {
            .Name = "colorSwatch",
            .Location = New Point(216, 14),
            .Size = New Size(20, 20),
            .BackColor = GlowColor,
            .BorderStyle = BorderStyle.FixedSingle
        }

        Dim lblAlpha As New Label() With {
            .Text = "Alpha (strength / start transparency):",
            .Location = New Point(12, 52),
            .AutoSize = True
        }
        lblAlphaValue = New Label() With {
            .Text = GlowAlpha.ToString(),
            .Location = New Point(278, 52),
            .AutoSize = True
        }
        trkAlpha = New TrackBar() With {
            .Location = New Point(12, 76),
            .Size = New Size(302, 42),
            .Minimum = 0,
            .Maximum = 255,
            .Value = GlowAlpha,
            .TickFrequency = 15,
            .SmallChange = 1,
            .LargeChange = 16
        }
        AddHandler trkAlpha.ValueChanged, AddressOf Alpha_ValueChanged

        Dim lblRadius As New Label() With {
            .Text = "Distance (pixels):",
            .Location = New Point(12, 126),
            .AutoSize = True
        }
        lblRadiusValue = New Label() With {
            .Text = GlowRadius.ToString(),
            .Location = New Point(278, 126),
            .AutoSize = True
        }
        trkRadius = New TrackBar() With {
            .Location = New Point(12, 150),
            .Size = New Size(302, 42),
            .Minimum = 0,
            .Maximum = 64,
            .Value = GlowRadius,
            .TickFrequency = 4,
            .SmallChange = 1,
            .LargeChange = 4
        }
        AddHandler trkRadius.ValueChanged, AddressOf Radius_ValueChanged

        chkInside = New CheckBox() With {
            .Text = "Apply inside image (off = outside outline)",
            .Location = New Point(12, 200),
            .AutoSize = True,
            .Checked = ApplyInside
        }

        Dim hint As New Label() With {
            .Text = "With no selection, transparent pixels get the outline glow and" & vbCrLf &
                    "semi-transparent pixels get glow inside as well. With a selection," & vbCrLf &
                    "only pixels inside the selection are changed.",
            .Location = New Point(12, 222),
            .Size = New Size(302, 40),
            .ForeColor = SystemColors.GrayText
        }

        Dim btnOK As New Button() With {
            .Text = "Apply",
            .DialogResult = DialogResult.OK,
            .Location = New Point(150, 268),
            .Width = 80
        }
        Dim btnCancel As New Button() With {
            .Text = "Cancel",
            .DialogResult = DialogResult.Cancel,
            .Location = New Point(240, 268),
            .Width = 80
        }

        Me.Controls.AddRange(New Control() {
            lblColor, btnPickColor, colorSwatch,
            lblAlpha, lblAlphaValue, trkAlpha,
            lblRadius, lblRadiusValue, trkRadius,
            chkInside, hint, btnOK, btnCancel
        })
        Me.AcceptButton = btnOK
        Me.CancelButton = btnCancel
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        GlowColor = btnPickColor.BackColor
        colorSwatch.BackColor = GlowColor
    End Sub

    Private Sub PickColor_Click(sender As Object, e As EventArgs)
        Using cd As New ColorDialog()
            cd.Color = GlowColor
            cd.FullOpen = True
            If cd.ShowDialog(Me) = DialogResult.OK Then
                GlowColor = cd.Color
                btnPickColor.BackColor = GlowColor
                colorSwatch.BackColor = GlowColor
            End If
        End Using
    End Sub

    Private Sub Alpha_ValueChanged(sender As Object, e As EventArgs)
        lblAlphaValue.Text = trkAlpha.Value.ToString()
    End Sub

    Private Sub Radius_ValueChanged(sender As Object, e As EventArgs)
        lblRadiusValue.Text = trkRadius.Value.ToString()
    End Sub

    ' Colours are stored as real property values: control BackColor can be
    ' themed/darkened by Windows when the dialog is reopened.
    Protected Overrides Sub SaveExtraValues(values As Dictionary(Of String, Object))
        values("GlowColor") = GlowColor
    End Sub

    Protected Overrides Sub LoadExtraValues(values As Dictionary(Of String, Object))
        Dim value As Object = Nothing
        If values.TryGetValue("GlowColor", value) Then
            GlowColor = DirectCast(value, Color)
            btnPickColor.BackColor = GlowColor
            colorSwatch.BackColor = GlowColor
        End If
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If Me.DialogResult = DialogResult.OK Then
            GlowAlpha = trkAlpha.Value
            GlowRadius = trkRadius.Value
            ApplyInside = chkInside.Checked
        End If
        MyBase.OnFormClosing(e)
    End Sub
End Class

' Outline settings are remembered by RememberedDialog (keyed by this class), so
' reopening the dialog keeps the values from the last time it was used.
Public Class OutlineDialog
    Inherits RememberedDialog

    ' Values the caller reads after the dialog was accepted.
    Public Property OutlineColor As Color = Color.Black
    Public Property OutlineStrength As Integer = 4
    Public Property OutlineOpacity As Integer = 100
    Public Property ApplyInside As Boolean = False
    Public Property RoundedCorners As Boolean = False

    Private btnPickColor As Button
    Private colorSwatch As Panel
    Private trkStrength As TrackBar
    Private numStrength As NumericUpDown
    Private trkOpacity As TrackBar
    Private numOpacity As NumericUpDown
    Private chkInside As CheckBox
    Private chkRounded As CheckBox
    Private changingValues As Boolean = False

    Public Sub New()
        Me.Text = "Outline"
        Me.FormBorderStyle = FormBorderStyle.FixedDialog
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.StartPosition = FormStartPosition.CenterParent
        Me.ClientSize = New Size(330, 340)

        Dim lblColor As New Label() With {
            .Text = "Outline color:",
            .Location = New Point(12, 16),
            .AutoSize = True
        }
        btnPickColor = New Button() With {
            .Name = "btnPickColor",
            .Text = "Pick color...",
            .Location = New Point(88, 12),
            .Size = New Size(120, 26),
            .BackColor = OutlineColor,
            .FlatStyle = FlatStyle.Flat,
            .UseVisualStyleBackColor = False
        }
        AddHandler btnPickColor.Click, AddressOf PickColor_Click

        colorSwatch = New Panel() With {
            .Name = "colorSwatch",
            .Location = New Point(216, 14),
            .Size = New Size(20, 20),
            .BackColor = OutlineColor,
            .BorderStyle = BorderStyle.FixedSingle
        }

        Dim lblStrength As New Label() With {
            .Text = "Strength (pixels):",
            .Location = New Point(12, 52),
            .AutoSize = True
        }
        numStrength = New NumericUpDown() With {
            .Name = "numStrength",
            .Location = New Point(260, 49),
            .Width = 56,
            .Minimum = 0,
            .Maximum = 100,
            .Value = CDec(Math.Max(0, Math.Min(100, OutlineStrength)))
        }
        trkStrength = New TrackBar() With {
            .Name = "trkStrength",
            .Location = New Point(12, 74),
            .Size = New Size(302, 42),
            .Minimum = 0,
            .Maximum = 100,
            .Value = Math.Max(0, Math.Min(100, OutlineStrength)),
            .TickFrequency = 5,
            .SmallChange = 1,
            .LargeChange = 5
        }
        AddHandler trkStrength.ValueChanged, AddressOf StrengthTrack_ValueChanged
        AddHandler numStrength.ValueChanged, AddressOf StrengthNumber_ValueChanged

        Dim lblOpacity As New Label() With {
            .Text = "Opacity (%):",
            .Location = New Point(12, 126),
            .AutoSize = True
        }
        numOpacity = New NumericUpDown() With {
            .Name = "numOpacity",
            .Location = New Point(260, 123),
            .Width = 56,
            .Minimum = 0,
            .Maximum = 100,
            .Value = CDec(Math.Max(0, Math.Min(100, OutlineOpacity)))
        }
        trkOpacity = New TrackBar() With {
            .Name = "trkOpacity",
            .Location = New Point(12, 148),
            .Size = New Size(302, 42),
            .Minimum = 0,
            .Maximum = 100,
            .Value = Math.Max(0, Math.Min(100, OutlineOpacity)),
            .TickFrequency = 5,
            .SmallChange = 1,
            .LargeChange = 5
        }
        AddHandler trkOpacity.ValueChanged, AddressOf OpacityTrack_ValueChanged
        AddHandler numOpacity.ValueChanged, AddressOf OpacityNumber_ValueChanged

        chkInside = New CheckBox() With {
            .Name = "chkInside",
            .Text = "Apply inside image (off = outside outline)",
            .Location = New Point(12, 200),
            .AutoSize = True,
            .Checked = ApplyInside
        }
        chkRounded = New CheckBox() With {
            .Name = "chkRounded",
            .Text = "Rounded corners (off = squared corners)",
            .Location = New Point(12, 224),
            .AutoSize = True,
            .Checked = RoundedCorners
        }

        Dim hint As New Label() With {
            .Text = "With no selection, the outline follows the image edge and" & vbCrLf &
                    "semi-transparent pixels are included. With a selection, only" & vbCrLf &
                    "pixels inside the selection are changed.",
            .Location = New Point(12, 248),
            .Size = New Size(302, 40),
            .ForeColor = SystemColors.GrayText
        }

        Dim btnOK As New Button() With {
            .Text = "Apply",
            .DialogResult = DialogResult.OK,
            .Location = New Point(160, 300),
            .Width = 80
        }
        Dim btnCancel As New Button() With {
            .Text = "Cancel",
            .DialogResult = DialogResult.Cancel,
            .Location = New Point(250, 300),
            .Width = 80
        }

        Me.Controls.AddRange(New Control() {
            lblColor, btnPickColor, colorSwatch,
            lblStrength, numStrength, trkStrength,
            lblOpacity, numOpacity, trkOpacity,
            chkInside, chkRounded, hint, btnOK, btnCancel
        })
        Me.AcceptButton = btnOK
        Me.CancelButton = btnCancel
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        ' The base class restores every named control; make the paired
        ' controls agree and refresh the real (non-themed) colour.
        numStrength.Value = CDec(trkStrength.Value)
        numOpacity.Value = CDec(trkOpacity.Value)
        btnPickColor.BackColor = OutlineColor
        colorSwatch.BackColor = OutlineColor
    End Sub

    Private Sub PickColor_Click(sender As Object, e As EventArgs)
        Using cd As New ColorDialog()
            cd.Color = OutlineColor
            cd.FullOpen = True
            If cd.ShowDialog(Me) = DialogResult.OK Then
                OutlineColor = cd.Color
                btnPickColor.BackColor = OutlineColor
                colorSwatch.BackColor = OutlineColor
            End If
        End Using
    End Sub

    Private Sub StrengthTrack_ValueChanged(sender As Object, e As EventArgs)
        If changingValues Then Return
        changingValues = True
        numStrength.Value = CDec(trkStrength.Value)
        changingValues = False
    End Sub

    Private Sub StrengthNumber_ValueChanged(sender As Object, e As EventArgs)
        If changingValues Then Return
        changingValues = True
        trkStrength.Value = CInt(numStrength.Value)
        changingValues = False
    End Sub

    Private Sub OpacityTrack_ValueChanged(sender As Object, e As EventArgs)
        If changingValues Then Return
        changingValues = True
        numOpacity.Value = CDec(trkOpacity.Value)
        changingValues = False
    End Sub

    Private Sub OpacityNumber_ValueChanged(sender As Object, e As EventArgs)
        If changingValues Then Return
        changingValues = True
        trkOpacity.Value = CInt(numOpacity.Value)
        changingValues = False
    End Sub

    Protected Overrides Sub SaveExtraValues(values As Dictionary(Of String, Object))
        values("OutlineColor") = OutlineColor
    End Sub

    Protected Overrides Sub LoadExtraValues(values As Dictionary(Of String, Object))
        Dim value As Object = Nothing
        If values.TryGetValue("OutlineColor", value) Then
            OutlineColor = DirectCast(value, Color)
            btnPickColor.BackColor = OutlineColor
            colorSwatch.BackColor = OutlineColor
        End If
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If Me.DialogResult = DialogResult.OK Then
            OutlineStrength = trkStrength.Value
            OutlineOpacity = CInt(numOpacity.Value)
            ApplyInside = chkInside.Checked
            RoundedCorners = chkRounded.Checked
        End If
        MyBase.OnFormClosing(e)
    End Sub
End Class

Public Enum GradientFillMode
    LeftToRight = 0
    RightToLeft = 1
    TopToBottom = 2
    BottomToTop = 3
    CenterToEdges = 4
    EdgesToCenter = 5
End Enum

' Gradient settings are remembered by RememberedDialog, including both colours
' (with their alpha) and the direction/replace options.
Public Class GradientFillDialog
    Inherits RememberedDialog

    Public Property GradientColor1 As Color = Color.FromArgb(255, 255, 255, 255)
    Public Property GradientColor2 As Color = Color.FromArgb(255, 0, 0, 0)
    Public Property GradientMode As GradientFillMode = GradientFillMode.LeftToRight
    Public Property ReplaceBehind As Boolean = False

    Private btnPickColor1 As Button
    Private btnPickColor2 As Button
    Private colorSwatch1 As Panel
    Private colorSwatch2 As Panel
    Private numAlpha1 As NumericUpDown
    Private numAlpha2 As NumericUpDown
    Private cmbMode As ComboBox
    Private chkReplace As CheckBox
    Private changingValues As Boolean = False

    Public Sub New()
        Me.Text = "Gradient Fill"
        Me.FormBorderStyle = FormBorderStyle.FixedDialog
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.StartPosition = FormStartPosition.CenterParent
        Me.ClientSize = New Size(340, 315)

        Dim lblColor1 As New Label() With {
            .Text = "Color 1:",
            .Location = New Point(12, 16),
            .AutoSize = True
        }
        btnPickColor1 = New Button() With {
            .Name = "btnPickColor1",
            .Text = "Pick color...",
            .Location = New Point(70, 12),
            .Size = New Size(120, 26),
            .BackColor = Color.FromArgb(255, GradientColor1.R, GradientColor1.G, GradientColor1.B),
            .FlatStyle = FlatStyle.Flat,
            .UseVisualStyleBackColor = False
        }
        AddHandler btnPickColor1.Click, AddressOf PickColor1_Click
        colorSwatch1 = New Panel() With {
            .Name = "colorSwatch1",
            .Location = New Point(198, 14),
            .Size = New Size(20, 20),
            .BackColor = GradientColor1,
            .BorderStyle = BorderStyle.FixedSingle
        }
        Dim lblAlpha1 As New Label() With {
            .Text = "Alpha:",
            .Location = New Point(226, 16),
            .AutoSize = True
        }
        numAlpha1 = New NumericUpDown() With {
            .Name = "numAlpha1",
            .Location = New Point(270, 13),
            .Width = 55,
            .Minimum = 0,
            .Maximum = 255,
            .Value = CDec(GradientColor1.A)
        }
        AddHandler numAlpha1.ValueChanged, AddressOf Alpha1_ValueChanged

        Dim lblColor2 As New Label() With {
            .Text = "Color 2:",
            .Location = New Point(12, 52),
            .AutoSize = True
        }
        btnPickColor2 = New Button() With {
            .Name = "btnPickColor2",
            .Text = "Pick color...",
            .Location = New Point(70, 48),
            .Size = New Size(120, 26),
            .BackColor = Color.FromArgb(255, GradientColor2.R, GradientColor2.G, GradientColor2.B),
            .FlatStyle = FlatStyle.Flat,
            .UseVisualStyleBackColor = False
        }
        AddHandler btnPickColor2.Click, AddressOf PickColor2_Click
        colorSwatch2 = New Panel() With {
            .Name = "colorSwatch2",
            .Location = New Point(198, 50),
            .Size = New Size(20, 20),
            .BackColor = GradientColor2,
            .BorderStyle = BorderStyle.FixedSingle
        }
        Dim lblAlpha2 As New Label() With {
            .Text = "Alpha:",
            .Location = New Point(226, 52),
            .AutoSize = True
        }
        numAlpha2 = New NumericUpDown() With {
            .Name = "numAlpha2",
            .Location = New Point(270, 49),
            .Width = 55,
            .Minimum = 0,
            .Maximum = 255,
            .Value = CDec(GradientColor2.A)
        }
        AddHandler numAlpha2.ValueChanged, AddressOf Alpha2_ValueChanged

        Dim btnSwap As New Button() With {
            .Text = "Swap colors",
            .Location = New Point(70, 84),
            .Size = New Size(120, 26)
        }
        AddHandler btnSwap.Click, AddressOf SwapColors_Click

        Dim lblMode As New Label() With {
            .Text = "Fill direction:",
            .Location = New Point(12, 126),
            .AutoSize = True
        }
        cmbMode = New ComboBox() With {
            .Name = "cmbMode",
            .DropDownStyle = ComboBoxStyle.DropDownList,
            .Location = New Point(100, 123),
            .Width = 225
        }
        cmbMode.Items.AddRange(New Object() {
            "Left to Right",
            "Right to Left",
            "Top to Bottom",
            "Bottom to Top",
            "Center to Edges (sphere)",
            "Edges to Center"
        })
        cmbMode.SelectedIndex = CInt(GradientMode)

        chkReplace = New CheckBox() With {
            .Name = "chkReplace",
            .Text = "Replace the image behind with the gradient",
            .Location = New Point(12, 160),
            .AutoSize = True,
            .Checked = ReplaceBehind
        }

        Dim hint As New Label() With {
            .Text = "Without a selection the gradient fills the whole frame. With a" & vbCrLf &
                    "selection only the selected pixels are changed. For a sphere," & vbCrLf &
                    "try Color 1 with some alpha and Color 2 fully transparent.",
            .Location = New Point(12, 192),
            .Size = New Size(310, 48),
            .ForeColor = SystemColors.GrayText
        }

        Dim btnOK As New Button() With {
            .Text = "Apply",
            .DialogResult = DialogResult.OK,
            .Location = New Point(170, 275),
            .Width = 80
        }
        Dim btnCancel As New Button() With {
            .Text = "Cancel",
            .DialogResult = DialogResult.Cancel,
            .Location = New Point(260, 275),
            .Width = 80
        }

        Me.Controls.AddRange(New Control() {
            lblColor1, btnPickColor1, colorSwatch1, lblAlpha1, numAlpha1,
            lblColor2, btnPickColor2, colorSwatch2, lblAlpha2, numAlpha2,
            btnSwap, lblMode, cmbMode, chkReplace, hint, btnOK, btnCancel
        })
        Me.AcceptButton = btnOK
        Me.CancelButton = btnCancel
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        If cmbMode.SelectedIndex < 0 OrElse cmbMode.SelectedIndex >= cmbMode.Items.Count Then
            cmbMode.SelectedIndex = CInt(GradientFillMode.LeftToRight)
        End If
        changingValues = True
        numAlpha1.Value = CDec(GradientColor1.A)
        numAlpha2.Value = CDec(GradientColor2.A)
        changingValues = False
        RefreshColorControls()
    End Sub

    Private Sub RefreshColorControls()
        btnPickColor1.BackColor = Color.FromArgb(255, GradientColor1.R, GradientColor1.G, GradientColor1.B)
        btnPickColor2.BackColor = Color.FromArgb(255, GradientColor2.R, GradientColor2.G, GradientColor2.B)
        colorSwatch1.BackColor = GradientColor1
        colorSwatch2.BackColor = GradientColor2
    End Sub

    Private Sub PickColor1_Click(sender As Object, e As EventArgs)
        Using cd As New ColorDialog()
            cd.Color = GradientColor1
            cd.FullOpen = True
            If cd.ShowDialog(Me) = DialogResult.OK Then
                GradientColor1 = Color.FromArgb(CInt(numAlpha1.Value), cd.Color.R, cd.Color.G, cd.Color.B)
                RefreshColorControls()
            End If
        End Using
    End Sub

    Private Sub PickColor2_Click(sender As Object, e As EventArgs)
        Using cd As New ColorDialog()
            cd.Color = GradientColor2
            cd.FullOpen = True
            If cd.ShowDialog(Me) = DialogResult.OK Then
                GradientColor2 = Color.FromArgb(CInt(numAlpha2.Value), cd.Color.R, cd.Color.G, cd.Color.B)
                RefreshColorControls()
            End If
        End Using
    End Sub

    Private Sub Alpha1_ValueChanged(sender As Object, e As EventArgs)
        If changingValues Then Return
        GradientColor1 = Color.FromArgb(CInt(numAlpha1.Value), GradientColor1.R, GradientColor1.G, GradientColor1.B)
        colorSwatch1.BackColor = GradientColor1
    End Sub

    Private Sub Alpha2_ValueChanged(sender As Object, e As EventArgs)
        If changingValues Then Return
        GradientColor2 = Color.FromArgb(CInt(numAlpha2.Value), GradientColor2.R, GradientColor2.G, GradientColor2.B)
        colorSwatch2.BackColor = GradientColor2
    End Sub

    Private Sub SwapColors_Click(sender As Object, e As EventArgs)
        Dim first As Color = GradientColor1
        GradientColor1 = GradientColor2
        GradientColor2 = first
        changingValues = True
        numAlpha1.Value = CDec(GradientColor1.A)
        numAlpha2.Value = CDec(GradientColor2.A)
        changingValues = False
        RefreshColorControls()
    End Sub

    Protected Overrides Sub SaveExtraValues(values As Dictionary(Of String, Object))
        values("GradientColor1") = GradientColor1
        values("GradientColor2") = GradientColor2
    End Sub

    Protected Overrides Sub LoadExtraValues(values As Dictionary(Of String, Object))
        Dim value As Object = Nothing
        If values.TryGetValue("GradientColor1", value) Then GradientColor1 = DirectCast(value, Color)
        If values.TryGetValue("GradientColor2", value) Then GradientColor2 = DirectCast(value, Color)
        RefreshColorControls()
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If Me.DialogResult = DialogResult.OK Then
            GradientMode = DirectCast(cmbMode.SelectedIndex, GradientFillMode)
            ReplaceBehind = chkReplace.Checked
        End If
        MyBase.OnFormClosing(e)
    End Sub
End Class

' Applies the glow chosen in GlowDialog to a 32-bpp ARGB bitmap.
' selected(x, y) is Nothing when there is no active selection; otherwise only
' pixels for which it returns True are changed and can contribute to the glow.
Public Module GlowEffect
    Public Sub ApplyGlow(bmp As Bitmap, glowColor As Color, alpha As Integer,
                         radius As Integer, inside As Boolean,
                         Optional selected As Func(Of Integer, Integer, Boolean) = Nothing)
        If bmp Is Nothing OrElse alpha <= 0 Then Return

        Dim w As Integer = bmp.Width
        Dim h As Integer = bmp.Height
        If w <= 0 OrElse h <= 0 Then Return

        Dim r As Integer = Math.Min(64, Math.Max(0, radius))
        Dim bounds As New Rectangle(0, 0, w, h)
        Dim pixels(w * h - 1) As Integer

        Dim data As BitmapData = bmp.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)
        Try
            CopyStrided(data, pixels, w, h, False)
        Finally
            bmp.UnlockBits(data)
        End Try

        ' Source alpha, restricted to the current selection.
        Dim source(w * h - 1) As Integer
        Dim mask(w * h - 1) As Boolean
        For y As Integer = 0 To h - 1
            For x As Integer = 0 To w - 1
                Dim i As Integer = y * w + x
                Dim allowed As Boolean = (selected Is Nothing) OrElse selected(x, y)
                mask(i) = allowed
                If allowed Then
                    source(i) = (pixels(i) >> 24) And &HFF
                End If
            Next
        Next

        ' Distance to the nearest image edge (or to the nearest transparent
        ' pixel when glowing inside). This gives a real falloff instead of a
        ' flat band, and costs only two passes over the bitmap.
        Dim distances As Single() = BuildDistances(source, mask, w, h, inside)

        Dim gr As Integer = glowColor.R
        Dim gg As Integer = glowColor.G
        Dim gb As Integer = glowColor.B
        For y As Integer = 0 To h - 1
            For x As Integer = 0 To w - 1
                Dim i As Integer = y * w + x
                If Not mask(i) Then Continue For

                Dim distance As Single = distances(i)
                If distance > r Then Continue For
                Dim falloff As Single = 1.0F - distance / CSng(r + 1)
                Dim ga As Integer = CInt(Math.Min(255.0F, falloff * CSng(alpha)))
                If ga <= 0 Then Continue For

                Dim p As Integer = pixels(i)
                Dim pa As Integer = (p >> 24) And &HFF
                Dim pr As Integer = (p >> 16) And &HFF
                Dim pg As Integer = (p >> 8) And &HFF
                Dim pb As Integer = p And &HFF
                Dim nr As Integer
                Dim ng As Integer
                Dim nb As Integer
                Dim na As Integer

                If inside Then
                    ' Only pixels that already belong to the image glow inside;
                    ' fully transparent pixels are left empty.
                    If pa = 0 Then Continue For
                    Dim amount As Integer = ga * 3 \ 4
                    If amount <= 0 Then Continue For
                    Dim inv As Integer = 255 - amount
                    nr = (gr * amount + pr * inv) \ 255
                    ng = (gg * amount + pg * inv) \ 255
                    nb = (gb * amount + pb * inv) \ 255
                    na = Math.Max(pa, amount)
                Else
                    ' Outside outline: glow goes behind the image, so fully
                    ' opaque pixels are untouched and transparent pixels fill.
                    If pa = 255 Then Continue For
                    Dim contribution As Integer = ga * (255 - pa) \ 255
                    If contribution <= 0 Then Continue For
                    na = pa + contribution
                    nr = (pr * pa + gr * contribution) \ na
                    ng = (pg * pa + gg * contribution) \ na
                    nb = (pb * pa + gb * contribution) \ na
                End If

                pixels(i) = (na << 24) Or (nr << 16) Or (ng << 8) Or nb
            Next
        Next

        data = bmp.LockBits(bounds, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb)
        Try
            CopyStrided(data, pixels, w, h, True)
        Finally
            bmp.UnlockBits(data)
        End Try
    End Sub

    Friend Sub CopyStrided(data As BitmapData, pixels As Integer(), w As Integer, h As Integer, write As Boolean)
        If data.Stride = w * 4 Then
            If write Then
                Marshal.Copy(pixels, 0, data.Scan0, pixels.Length)
            Else
                Marshal.Copy(data.Scan0, pixels, 0, pixels.Length)
            End If
            Return
        End If

        For y As Integer = 0 To h - 1
            Dim dstIndex As Integer = y * w
            If write Then
                Marshal.Copy(pixels, dstIndex, IntPtr.Add(data.Scan0, y * data.Stride), w)
            Else
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), pixels, dstIndex, w)
            End If
        Next
    End Sub

    ' Two-pass chamfer distance transform. Outside glows start at pixels that
    ' have any opacity; inside glows start at fully transparent pixels.
    Friend Function BuildDistances(source As Integer(), mask As Boolean(),
                                    w As Integer, h As Integer, inside As Boolean,
                                    Optional rounded As Boolean = True) As Single()
        Dim dist(w * h - 1) As Single
        Dim infinity As Single = 1000000.0F
        ' Euclidean-like diagonals round the corners; unit diagonals give
        ' Chebyshev (square) corners, which is the "squared" outline style.
        Dim diagonal As Single = If(rounded, 1.41421356F, 1.0F)

        For i As Integer = 0 To dist.Length - 1
            If mask(i) Then
                Dim isSeed As Boolean = If(inside, source(i) = 0, source(i) > 0)
                dist(i) = If(isSeed, 0.0F, infinity)
            Else
                dist(i) = infinity
            End If
        Next

        For y As Integer = 0 To h - 1
            For x As Integer = 0 To w - 1
                Dim i As Integer = y * w + x
                If dist(i) = 0.0F Then Continue For
                If x > 0 AndAlso mask(i - 1) Then dist(i) = Math.Min(dist(i), dist(i - 1) + 1.0F)
                If y > 0 AndAlso mask(i - w) Then dist(i) = Math.Min(dist(i), dist(i - w) + 1.0F)
                If x > 0 AndAlso y > 0 AndAlso mask(i - w - 1) Then dist(i) = Math.Min(dist(i), dist(i - w - 1) + diagonal)
                If x < w - 1 AndAlso y > 0 AndAlso mask(i - w + 1) Then dist(i) = Math.Min(dist(i), dist(i - w + 1) + diagonal)
            Next
        Next

        For y As Integer = h - 1 To 0 Step -1
            For x As Integer = w - 1 To 0 Step -1
                Dim i As Integer = y * w + x
                If dist(i) = 0.0F Then Continue For
                If x < w - 1 AndAlso mask(i + 1) Then dist(i) = Math.Min(dist(i), dist(i + 1) + 1.0F)
                If y < h - 1 AndAlso mask(i + w) Then dist(i) = Math.Min(dist(i), dist(i + w) + 1.0F)
                If x < w - 1 AndAlso y < h - 1 AndAlso mask(i + w + 1) Then dist(i) = Math.Min(dist(i), dist(i + w + 1) + diagonal)
                If x > 0 AndAlso y < h - 1 AndAlso mask(i + w - 1) Then dist(i) = Math.Min(dist(i), dist(i + w - 1) + diagonal)
            Next
        Next

        Return dist
    End Function
End Module

' Applies the outline chosen in OutlineDialog to a 32-bpp ARGB bitmap.
' selected(x, y) is Nothing when there is no active selection; otherwise only
' those pixels are changed and can seed the outline.
Public Module OutlineEffect
    Public Sub ApplyOutline(bmp As Bitmap, outlineColor As Color, strength As Integer,
                            opacityPercent As Integer, inside As Boolean, rounded As Boolean,
                            Optional selected As Func(Of Integer, Integer, Boolean) = Nothing)
        If bmp Is Nothing OrElse opacityPercent <= 0 Then Return

        Dim w As Integer = bmp.Width
        Dim h As Integer = bmp.Height
        If w <= 0 OrElse h <= 0 Then Return

        Dim width As Integer = Math.Min(100, Math.Max(0, strength))
        If width <= 0 Then Return
        Dim opacity As Integer = Math.Min(100, Math.Max(0, opacityPercent))

        Dim bounds As New Rectangle(0, 0, w, h)
        Dim pixels(w * h - 1) As Integer
        Dim data As BitmapData = bmp.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)
        Try
            GlowEffect.CopyStrided(data, pixels, w, h, False)
        Finally
            bmp.UnlockBits(data)
        End Try

        Dim source(w * h - 1) As Integer
        Dim mask(w * h - 1) As Boolean
        For y As Integer = 0 To h - 1
            For x As Integer = 0 To w - 1
                Dim i As Integer = y * w + x
                Dim allowed As Boolean = (selected Is Nothing) OrElse selected(x, y)
                mask(i) = allowed
                If allowed Then source(i) = (pixels(i) >> 24) And &HFF
            Next
        Next

        Dim distances As Single() = GlowEffect.BuildDistances(source, mask, w, h, inside, rounded)

        Dim gr As Integer = outlineColor.R
        Dim gg As Integer = outlineColor.G
        Dim gb As Integer = outlineColor.B
        Dim outlineAlpha As Integer = opacity * 255 \ 100
        If outlineAlpha <= 0 Then Return

        For y As Integer = 0 To h - 1
            For x As Integer = 0 To w - 1
                Dim i As Integer = y * w + x
                If Not mask(i) Then Continue For
                If distances(i) > width Then Continue For

                Dim p As Integer = pixels(i)
                Dim pa As Integer = (p >> 24) And &HFF
                Dim nr As Integer
                Dim ng As Integer
                Dim nb As Integer
                Dim na As Integer

                If inside Then
                    ' Keep transparent pixels empty; tint pixels that belong
                    ' to the image along its edge.
                    If pa = 0 Then Continue For
                    Dim inv As Integer = 255 - outlineAlpha
                    nr = (gr * outlineAlpha + ((p >> 16) And &HFF) * inv) \ 255
                    ng = (gg * outlineAlpha + ((p >> 8) And &HFF) * inv) \ 255
                    nb = (gb * outlineAlpha + (p And &HFF) * inv) \ 255
                    na = Math.Max(pa, outlineAlpha)
                Else
                    ' Outside outline goes behind the image, leaving opaque
                    ' pixels untouched and filling the transparent area.
                    If pa = 255 Then Continue For
                    Dim contribution As Integer = outlineAlpha * (255 - pa) \ 255
                    If contribution <= 0 Then Continue For
                    na = pa + contribution
                    nr = (((p >> 16) And &HFF) * pa + gr * contribution) \ na
                    ng = (((p >> 8) And &HFF) * pa + gg * contribution) \ na
                    nb = ((p And &HFF) * pa + gb * contribution) \ na
                End If

                pixels(i) = (na << 24) Or (nr << 16) Or (ng << 8) Or nb
            Next
        Next

        data = bmp.LockBits(bounds, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb)
        Try
            GlowEffect.CopyStrided(data, pixels, w, h, True)
        Finally
            bmp.UnlockBits(data)
        End Try
    End Sub
End Module

' Fills the canvas (or the selected pixels) with a two-colour gradient.
Public Module GradientEffect
    Public Sub ApplyGradient(bmp As Bitmap, color1 As Color, color2 As Color,
                             mode As GradientFillMode, replaceBehind As Boolean,
                             Optional selected As Func(Of Integer, Integer, Boolean) = Nothing)
        If bmp Is Nothing Then Return

        Dim w As Integer = bmp.Width
        Dim h As Integer = bmp.Height
        If w <= 0 OrElse h <= 0 Then Return

        Dim bounds As New Rectangle(0, 0, w, h)
        Dim pixels(w * h - 1) As Integer
        Dim data As BitmapData = bmp.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)
        Try
            GlowEffect.CopyStrided(data, pixels, w, h, False)
        Finally
            bmp.UnlockBits(data)
        End Try

        Dim r1 As Integer = color1.R
        Dim g1 As Integer = color1.G
        Dim b1 As Integer = color1.B
        Dim a1 As Integer = color1.A
        Dim r2 As Integer = color2.R
        Dim g2 As Integer = color2.G
        Dim b2 As Integer = color2.B
        Dim a2 As Integer = color2.A
        Dim lastX As Double = Math.Max(1, w - 1)
        Dim lastY As Double = Math.Max(1, h - 1)
        Dim centerX As Double = CDbl(w - 1) / 2.0
        Dim centerY As Double = CDbl(h - 1) / 2.0
        Dim radiusX As Double = Math.Max(1.0, CDbl(w) / 2.0)
        Dim radiusY As Double = Math.Max(1.0, CDbl(h) / 2.0)

        For y As Integer = 0 To h - 1
            For x As Integer = 0 To w - 1
                Dim i As Integer = y * w + x
                If selected IsNot Nothing AndAlso Not selected(x, y) Then Continue For

                Dim t As Double
                Select Case mode
                    Case GradientFillMode.RightToLeft
                        t = (lastX - x) / lastX
                    Case GradientFillMode.TopToBottom
                        t = CDbl(y) / lastY
                    Case GradientFillMode.BottomToTop
                        t = (lastY - y) / lastY
                    Case GradientFillMode.CenterToEdges, GradientFillMode.EdgesToCenter
                        Dim nx As Double = (x - centerX) / radiusX
                        Dim ny As Double = (y - centerY) / radiusY
                        t = Math.Min(1.0, Math.Sqrt(nx * nx + ny * ny))
                        If mode = GradientFillMode.EdgesToCenter Then t = 1.0 - t
                    Case Else ' LeftToRight
                        t = CDbl(x) / lastX
                End Select
                If t < 0.0 Then t = 0.0
                If t > 1.0 Then t = 1.0

                Dim r As Integer = CInt(r1 + (r2 - r1) * t)
                Dim g As Integer = CInt(g1 + (g2 - g1) * t)
                Dim b As Integer = CInt(b1 + (b2 - b1) * t)
                Dim a As Integer = CInt(a1 + (a2 - a1) * t)
                Dim na As Integer

                If replaceBehind Then
                    pixels(i) = (a << 24) Or (r << 16) Or (g << 8) Or b
                    Continue For
                End If

                ' Source-over: the gradient is drawn on top of the old pixel.
                Dim p As Integer = pixels(i)
                Dim pa As Integer = (p >> 24) And &HFF
                Dim contribution As Integer = pa * (255 - a) \ 255
                na = a + contribution
                If na <= 0 Then
                    pixels(i) = 0
                    Continue For
                End If
                Dim nr As Integer = (r * a + ((p >> 16) And &HFF) * contribution) \ na
                Dim ng As Integer = (g * a + ((p >> 8) And &HFF) * contribution) \ na
                Dim nb As Integer = (b * a + (p And &HFF) * contribution) \ na
                pixels(i) = (na << 24) Or (nr << 16) Or (ng << 8) Or nb
            Next
        Next

        data = bmp.LockBits(bounds, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb)
        Try
            GlowEffect.CopyStrided(data, pixels, w, h, True)
        Finally
            bmp.UnlockBits(data)
        End Try
    End Sub
End Module
