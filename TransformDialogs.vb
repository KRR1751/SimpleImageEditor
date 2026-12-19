Imports System.Drawing
Imports System.Windows.Forms

' Base for every dialog in this project. Control values are remembered per
' dialog type and restored the next time that dialog is opened, so future
' dialogs only need to inherit this class to get the same behaviour.
Public MustInherit Class RememberedDialog
    Inherits Form

    Private Shared storedValues As New Dictionary(Of String, Dictionary(Of String, Object))()

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)

        Dim typeKey As String = Me.GetType().FullName
        Dim values As Dictionary(Of String, Object) = Nothing
        If Not storedValues.TryGetValue(typeKey, values) Then Return

        Dim controls As List(Of Control) = AllControls(Me.Controls)
        For i As Integer = 0 To controls.Count - 1
            Dim control As Control = controls(i)
            Dim entryKey As String = ControlKey(control, i)
            Dim value As Object = Nothing

            If values.TryGetValue(entryKey, value) Then ApplyValue(control, value)
            If TypeOf control Is NumericUpDown AndAlso values.TryGetValue(entryKey & ".Decimals", value) Then
                DirectCast(control, NumericUpDown).DecimalPlaces = CInt(value)
            End If
        Next

        LoadExtraValues(values)
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        Dim values As New Dictionary(Of String, Object)()

        Dim controls As List(Of Control) = AllControls(Me.Controls)
        For i As Integer = 0 To controls.Count - 1
            Dim control As Control = controls(i)
            Dim key As String = ControlKey(control, i)

            If TypeOf control Is NumericUpDown Then
                values(key) = DirectCast(control, NumericUpDown).Value
                values(key & ".Decimals") = DirectCast(control, NumericUpDown).DecimalPlaces
            ElseIf TypeOf control Is TrackBar Then
                values(key) = DirectCast(control, TrackBar).Value
            ElseIf TypeOf control Is CheckBox Then
                values(key) = DirectCast(control, CheckBox).Checked
            ElseIf TypeOf control Is RadioButton Then
                values(key) = DirectCast(control, RadioButton).Checked
            ElseIf TypeOf control Is ComboBox Then
                values(key) = DirectCast(control, ComboBox).SelectedIndex
            ElseIf TypeOf control Is TextBox Then
                values(key) = DirectCast(control, TextBox).Text
            End If
        Next

        SaveExtraValues(values)
        storedValues(Me.GetType().FullName) = values
        MyBase.OnFormClosing(e)
    End Sub

    Private Function ControlKey(control As Control, index As Integer) As String
        If String.IsNullOrEmpty(control.Name) Then Return "control" & index.ToString()
        Return control.Name
    End Function

    Private Function AllControls(controls As Control.ControlCollection) As List(Of Control)
        Dim result As New List(Of Control)()
        For Each control As Control In controls
            result.Add(control)
            If control.HasChildren Then result.AddRange(AllControls(control.Controls))
        Next
        Return result
    End Function

    Private Sub ApplyValue(control As Control, value As Object)
        If value Is Nothing Then Return

        If TypeOf control Is NumericUpDown Then
            DirectCast(control, NumericUpDown).Value = CDec(value)
        ElseIf TypeOf control Is TrackBar Then
            DirectCast(control, TrackBar).Value = CInt(value)
        ElseIf TypeOf control Is CheckBox Then
            DirectCast(control, CheckBox).Checked = CBool(value)
        ElseIf TypeOf control Is RadioButton Then
            DirectCast(control, RadioButton).Checked = CBool(value)
        ElseIf TypeOf control Is ComboBox Then
            DirectCast(control, ComboBox).SelectedIndex = CInt(value)
        ElseIf TypeOf control Is TextBox Then
            DirectCast(control, TextBox).Text = value.ToString()
        End If
    End Sub

    ' Derived dialogs store real property values (such as colours) here
    ' instead of control colours, which Windows may theme/darken.
    Protected Overridable Sub SaveExtraValues(values As Dictionary(Of String, Object))
    End Sub

    Protected Overridable Sub LoadExtraValues(values As Dictionary(Of String, Object))
    End Sub
End Class

Public Class NewImageDialog
    Inherits RememberedDialog

    Public Property TargetWidth As Integer
    Public Property TargetHeight As Integer

    Private ReadOnly baseWidth As Integer
    Private ReadOnly baseHeight As Integer
    Private numWidth As NumericUpDown
    Private numHeight As NumericUpDown
    Private lockAspectCheckBox As CheckBox
    Private changingValues As Boolean = False

    Public Sub New(currentWidth As Integer, currentHeight As Integer)
        baseWidth = Math.Max(1, currentWidth)
        baseHeight = Math.Max(1, currentHeight)
        Me.Text = "New Image"
        Me.FormBorderStyle = FormBorderStyle.FixedDialog
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.StartPosition = FormStartPosition.CenterParent
        Me.ClientSize = New Size(240, 155)

        Dim lblWidth As New Label() With {.Text = "Width (px):", .Location = New Point(12, 16), .AutoSize = True}
        numWidth = New NumericUpDown() With {
            .Location = New Point(100, 13),
            .Width = 120,
            .Minimum = 1,
            .Maximum = 10000,
            .Value = CDec(Math.Max(1, Math.Min(10000, baseWidth)))
        }

        Dim lblHeight As New Label() With {.Text = "Height (px):", .Location = New Point(12, 48), .AutoSize = True}
        numHeight = New NumericUpDown() With {
            .Location = New Point(100, 45),
            .Width = 120,
            .Minimum = 1,
            .Maximum = 10000,
            .Value = CDec(Math.Max(1, Math.Min(10000, baseHeight)))
        }

        lockAspectCheckBox = New CheckBox() With {
            .Text = "Lock aspect ratio",
            .Location = New Point(12, 78),
            .AutoSize = True,
            .Checked = True
        }

        Dim btnOK As New Button() With {.Text = "Create", .DialogResult = DialogResult.OK, .Location = New Point(38, 110), .Width = 80}
        Dim btnCancel As New Button() With {.Text = "Cancel", .DialogResult = DialogResult.Cancel, .Location = New Point(128, 110), .Width = 80}

        Me.Controls.AddRange(New Control() {lblWidth, numWidth, lblHeight, numHeight, lockAspectCheckBox, btnOK, btnCancel})
        AddHandler numWidth.ValueChanged, AddressOf Width_ValueChanged
        AddHandler numHeight.ValueChanged, AddressOf Height_ValueChanged
        AddHandler lockAspectCheckBox.CheckedChanged, AddressOf LockAspect_CheckedChanged
        Me.AcceptButton = btnOK
        Me.CancelButton = btnCancel
    End Sub

    Private Sub Width_ValueChanged(sender As Object, e As EventArgs)
        If changingValues OrElse Not lockAspectCheckBox.Checked Then Return
        changingValues = True
        Dim height As Decimal = Decimal.Round(numWidth.Value * CDec(baseHeight) / CDec(baseWidth), 0, MidpointRounding.AwayFromZero)
        numHeight.Value = Math.Max(numHeight.Minimum, Math.Min(numHeight.Maximum, height))
        changingValues = False
    End Sub

    Private Sub Height_ValueChanged(sender As Object, e As EventArgs)
        If changingValues OrElse Not lockAspectCheckBox.Checked Then Return
        changingValues = True
        Dim width As Decimal = Decimal.Round(numHeight.Value * CDec(baseWidth) / CDec(baseHeight), 0, MidpointRounding.AwayFromZero)
        numWidth.Value = Math.Max(numWidth.Minimum, Math.Min(numWidth.Maximum, width))
        changingValues = False
    End Sub

    Private Sub LockAspect_CheckedChanged(sender As Object, e As EventArgs)
        If Not lockAspectCheckBox.Checked OrElse changingValues Then Return
        changingValues = True
        Dim height As Decimal = Decimal.Round(numWidth.Value * CDec(baseHeight) / CDec(baseWidth), 0, MidpointRounding.AwayFromZero)
        numHeight.Value = Math.Max(numHeight.Minimum, Math.Min(numHeight.Maximum, height))
        changingValues = False
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If Me.DialogResult = DialogResult.OK Then
            TargetWidth = CInt(numWidth.Value)
            TargetHeight = CInt(numHeight.Value)
        End If
        MyBase.OnFormClosing(e)
    End Sub
End Class

Public Class ScaleDialog
    Inherits RememberedDialog

    Private ReadOnly baseWidth As Integer
    Private ReadOnly baseHeight As Integer

    Private numWidth As NumericUpDown
    Private numHeight As NumericUpDown
    Private unitCombo As ComboBox
    Private lockAspectCheckBox As CheckBox
    Private changingValues As Boolean = False

    Public ReadOnly Property TargetWidth As Integer
        Get
            Return GetTargetPixels(numWidth.Value, baseWidth)
        End Get
    End Property

    Public ReadOnly Property TargetHeight As Integer
        Get
            Return GetTargetPixels(numHeight.Value, baseHeight)
        End Get
    End Property

    Public Sub New(currentWidth As Integer, currentHeight As Integer)
        baseWidth = Math.Max(1, currentWidth)
        baseHeight = Math.Max(1, currentHeight)
        Me.Text = "Scale"
        Me.FormBorderStyle = FormBorderStyle.FixedDialog
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.StartPosition = FormStartPosition.CenterParent
        Me.ClientSize = New Size(330, 175)

        Dim lblW As New Label() With {.Text = "Width:", .Location = New Point(12, 17), .AutoSize = True}
        numWidth = New NumericUpDown() With {
            .Location = New Point(82, 14),
            .Width = 115,
            .Minimum = 1,
            .Maximum = 10000,
            .Value = CDec(Math.Max(1, Math.Min(10000, baseWidth)))
        }

        Dim lblH As New Label() With {.Text = "Height:", .Location = New Point(12, 47), .AutoSize = True}
        numHeight = New NumericUpDown() With {
            .Location = New Point(82, 44),
            .Width = 115,
            .Minimum = 1,
            .Maximum = 10000,
            .Value = CDec(Math.Max(1, Math.Min(10000, baseHeight)))
        }

        Dim lblUnits As New Label() With {.Text = "Units:", .Location = New Point(215, 17), .AutoSize = True}
        unitCombo = New ComboBox() With {
            .DropDownStyle = ComboBoxStyle.DropDownList,
            .Location = New Point(215, 38),
            .Width = 100
        }
        unitCombo.Items.AddRange(New Object() {"Pixels", "Percent"})
        unitCombo.SelectedIndex = 0

        lockAspectCheckBox = New CheckBox() With {
            .Text = "Lock aspect ratio",
            .Location = New Point(12, 82),
            .AutoSize = True,
            .Checked = True
        }

        Dim btnOK As New Button() With {.Text = "OK", .DialogResult = DialogResult.OK, .Location = New Point(112, 128), .Width = 85}
        Dim btnCancel As New Button() With {.Text = "Cancel", .DialogResult = DialogResult.Cancel, .Location = New Point(207, 128), .Width = 85}

        Me.Controls.AddRange(New Control() {lblW, numWidth, lblH, numHeight, lblUnits, unitCombo, lockAspectCheckBox, btnOK, btnCancel})
        AddHandler numWidth.ValueChanged, AddressOf Width_ValueChanged
        AddHandler numHeight.ValueChanged, AddressOf Height_ValueChanged
        AddHandler unitCombo.SelectedIndexChanged, AddressOf Units_SelectedIndexChanged
        Me.AcceptButton = btnOK
        Me.CancelButton = btnCancel
    End Sub

    Private Function GetTargetPixels(value As Decimal, baseValue As Integer) As Integer
        Dim pixels As Decimal = value
        If unitCombo.SelectedIndex = 1 Then
            pixels = Decimal.Round(CDec(baseValue) * value / 100D, 0, MidpointRounding.AwayFromZero)
        End If
        Return CInt(Math.Max(1D, Math.Min(10000D, pixels)))
    End Function

    Private Sub Width_ValueChanged(sender As Object, e As EventArgs)
        If changingValues OrElse Not lockAspectCheckBox.Checked Then Return
        changingValues = True
        If unitCombo.SelectedIndex = 1 Then
            numHeight.Value = Math.Max(numHeight.Minimum, Math.Min(numHeight.Maximum, numWidth.Value))
        Else
            Dim height As Decimal = Decimal.Round(numWidth.Value * CDec(baseHeight) / CDec(baseWidth), 0, MidpointRounding.AwayFromZero)
            numHeight.Value = Math.Max(numHeight.Minimum, Math.Min(numHeight.Maximum, height))
        End If
        changingValues = False
    End Sub

    Private Sub Height_ValueChanged(sender As Object, e As EventArgs)
        If changingValues OrElse Not lockAspectCheckBox.Checked Then Return
        changingValues = True
        If unitCombo.SelectedIndex = 1 Then
            numWidth.Value = Math.Max(numWidth.Minimum, Math.Min(numWidth.Maximum, numHeight.Value))
        Else
            Dim width As Decimal = Decimal.Round(numHeight.Value * CDec(baseWidth) / CDec(baseHeight), 0, MidpointRounding.AwayFromZero)
            numWidth.Value = Math.Max(numWidth.Minimum, Math.Min(numWidth.Maximum, width))
        End If
        changingValues = False
    End Sub

    Private Sub Units_SelectedIndexChanged(sender As Object, e As EventArgs)
        If changingValues Then Return
        Dim width As Decimal = numWidth.Value
        Dim height As Decimal = numHeight.Value
        changingValues = True

        If unitCombo.SelectedIndex = 1 Then
            numWidth.DecimalPlaces = 1
            numHeight.DecimalPlaces = 1
            numWidth.Maximum = 1000D
            numHeight.Maximum = 1000D
            width = Decimal.Round(width * 100D / CDec(baseWidth), 1, MidpointRounding.AwayFromZero)
            height = Decimal.Round(height * 100D / CDec(baseHeight), 1, MidpointRounding.AwayFromZero)
        Else
            width = Decimal.Round(CDec(baseWidth) * width / 100D, 0, MidpointRounding.AwayFromZero)
            height = Decimal.Round(CDec(baseHeight) * height / 100D, 0, MidpointRounding.AwayFromZero)
            numWidth.DecimalPlaces = 0
            numHeight.DecimalPlaces = 0
            numWidth.Maximum = 10000D
            numHeight.Maximum = 10000D
        End If

        numWidth.Value = Math.Max(numWidth.Minimum, Math.Min(numWidth.Maximum, width))
        numHeight.Value = Math.Max(numHeight.Minimum, Math.Min(numHeight.Maximum, height))
        changingValues = False
    End Sub
End Class

Public Class EditResolutionDialog
    Inherits RememberedDialog

    Private ReadOnly baseWidth As Integer
    Private ReadOnly baseHeight As Integer
    Private numWidth As NumericUpDown
    Private numHeight As NumericUpDown
    Private unitCombo As ComboBox
    Private placementCombo As ComboBox
    Private resizeModeCombo As ComboBox
    Private lockAspectCheckBox As CheckBox
    Private changingValues As Boolean = False

    Public ReadOnly Property TargetWidth As Integer
        Get
            Return GetTargetPixels(numWidth.Value, baseWidth)
        End Get
    End Property

    Public ReadOnly Property TargetHeight As Integer
        Get
            Return GetTargetPixels(numHeight.Value, baseHeight)
        End Get
    End Property

    Public ReadOnly Property CenterImage As Boolean
        Get
            Return placementCombo.SelectedIndex = 1
        End Get
    End Property

    Public ReadOnly Property StretchToFit As Boolean
        Get
            Return resizeModeCombo.SelectedIndex = 1
        End Get
    End Property

    Public Sub New(currentWidth As Integer, currentHeight As Integer)
        baseWidth = Math.Max(1, currentWidth)
        baseHeight = Math.Max(1, currentHeight)
        Me.Text = "Edit Resolution"
        Me.FormBorderStyle = FormBorderStyle.FixedDialog
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.StartPosition = FormStartPosition.CenterParent
        Me.ClientSize = New Size(390, 255)

        Dim lblWidth As New Label() With {.Text = "Width:", .Location = New Point(12, 16), .AutoSize = True}
        numWidth = New NumericUpDown() With {
            .Location = New Point(82, 13),
            .Width = 115,
            .Minimum = 1,
            .Maximum = 10000,
            .Value = CDec(Math.Max(1, Math.Min(10000, baseWidth)))
        }
        Dim lblHeight As New Label() With {.Text = "Height:", .Location = New Point(12, 46), .AutoSize = True}
        numHeight = New NumericUpDown() With {
            .Location = New Point(82, 43),
            .Width = 115,
            .Minimum = 1,
            .Maximum = 10000,
            .Value = CDec(Math.Max(1, Math.Min(10000, baseHeight)))
        }

        Dim lblUnits As New Label() With {.Text = "Units:", .Location = New Point(220, 16), .AutoSize = True}
        unitCombo = New ComboBox() With {
            .DropDownStyle = ComboBoxStyle.DropDownList,
            .Location = New Point(220, 37),
            .Width = 145
        }
        unitCombo.Items.AddRange(New Object() {"Pixels", "Percent"})
        unitCombo.SelectedIndex = 0

        Dim lblPlacement As New Label() With {.Text = "Position existing pixels:", .Location = New Point(12, 80), .AutoSize = True}
        placementCombo = New ComboBox() With {
            .DropDownStyle = ComboBoxStyle.DropDownList,
            .Location = New Point(175, 76),
            .Width = 190
        }
        placementCombo.Items.AddRange(New Object() {"Keep top-left position", "Center existing image"})
        placementCombo.SelectedIndex = 0

        Dim lblResizeMode As New Label() With {.Text = "Resize existing image:", .Location = New Point(12, 113), .AutoSize = True}
        resizeModeCombo = New ComboBox() With {
            .DropDownStyle = ComboBoxStyle.DropDownList,
            .Location = New Point(175, 109),
            .Width = 190
        }
        resizeModeCombo.Items.AddRange(New Object() {"Keep current pixel size", "Stretch to fit"})
        resizeModeCombo.SelectedIndex = 0

        lockAspectCheckBox = New CheckBox() With {
            .Text = "Lock aspect ratio",
            .Location = New Point(12, 148),
            .AutoSize = True,
            .Checked = True
        }

        Dim btnOK As New Button() With {.Text = "Apply", .DialogResult = DialogResult.OK, .Location = New Point(195, 205), .Width = 80}
        Dim btnCancel As New Button() With {.Text = "Cancel", .DialogResult = DialogResult.Cancel, .Location = New Point(285, 205), .Width = 80}

        Me.Controls.AddRange(New Control() {lblWidth, numWidth, lblHeight, numHeight, lblUnits, unitCombo,
                                             lblPlacement, placementCombo, lblResizeMode, resizeModeCombo,
                                             lockAspectCheckBox, btnOK, btnCancel})
        AddHandler numWidth.ValueChanged, AddressOf Width_ValueChanged
        AddHandler numHeight.ValueChanged, AddressOf Height_ValueChanged
        AddHandler unitCombo.SelectedIndexChanged, AddressOf Units_SelectedIndexChanged
        AddHandler lockAspectCheckBox.CheckedChanged, AddressOf LockAspect_CheckedChanged
        Me.AcceptButton = btnOK
        Me.CancelButton = btnCancel
    End Sub

    Private Function GetTargetPixels(value As Decimal, baseValue As Integer) As Integer
        Dim pixels As Decimal = value
        If unitCombo.SelectedIndex = 1 Then
            pixels = Decimal.Round(CDec(baseValue) * value / 100D, 0, MidpointRounding.AwayFromZero)
        End If
        Return CInt(Math.Max(1D, Math.Min(10000D, pixels)))
    End Function

    Private Sub Units_SelectedIndexChanged(sender As Object, e As EventArgs)
        If changingValues Then Return
        Dim width As Decimal = numWidth.Value
        Dim height As Decimal = numHeight.Value
        changingValues = True

        If unitCombo.SelectedIndex = 1 Then
            width = Decimal.Round(width * 100D / CDec(baseWidth), 1, MidpointRounding.AwayFromZero)
            height = Decimal.Round(height * 100D / CDec(baseHeight), 1, MidpointRounding.AwayFromZero)
            numWidth.DecimalPlaces = 1
            numHeight.DecimalPlaces = 1
            numWidth.Maximum = 1000D
            numHeight.Maximum = 1000D
        Else
            width = Decimal.Round(CDec(baseWidth) * width / 100D, 0, MidpointRounding.AwayFromZero)
            height = Decimal.Round(CDec(baseHeight) * height / 100D, 0, MidpointRounding.AwayFromZero)
            numWidth.DecimalPlaces = 0
            numHeight.DecimalPlaces = 0
            numWidth.Maximum = 10000D
            numHeight.Maximum = 10000D
        End If

        If lockAspectCheckBox.Checked Then
            height = GetHeightFromWidth(width)
        End If
        numWidth.Value = Math.Max(numWidth.Minimum, Math.Min(numWidth.Maximum, width))
        numHeight.Value = Math.Max(numHeight.Minimum, Math.Min(numHeight.Maximum, height))
        changingValues = False
    End Sub

    Private Function GetHeightFromWidth(width As Decimal) As Decimal
        If unitCombo.SelectedIndex = 1 Then Return width
        Return Decimal.Round(width * CDec(baseHeight) / CDec(baseWidth), 0, MidpointRounding.AwayFromZero)
    End Function

    Private Function GetWidthFromHeight(height As Decimal) As Decimal
        If unitCombo.SelectedIndex = 1 Then Return height
        Return Decimal.Round(height * CDec(baseWidth) / CDec(baseHeight), 0, MidpointRounding.AwayFromZero)
    End Function

    Private Sub Width_ValueChanged(sender As Object, e As EventArgs)
        If changingValues OrElse Not lockAspectCheckBox.Checked Then Return
        changingValues = True
        numHeight.Value = Math.Max(numHeight.Minimum, Math.Min(numHeight.Maximum, GetHeightFromWidth(numWidth.Value)))
        changingValues = False
    End Sub

    Private Sub Height_ValueChanged(sender As Object, e As EventArgs)
        If changingValues OrElse Not lockAspectCheckBox.Checked Then Return
        changingValues = True
        numWidth.Value = Math.Max(numWidth.Minimum, Math.Min(numWidth.Maximum, GetWidthFromHeight(numHeight.Value)))
        changingValues = False
    End Sub

    Private Sub LockAspect_CheckedChanged(sender As Object, e As EventArgs)
        If Not lockAspectCheckBox.Checked OrElse changingValues Then Return
        changingValues = True
        numHeight.Value = Math.Max(numHeight.Minimum, Math.Min(numHeight.Maximum, GetHeightFromWidth(numWidth.Value)))
        changingValues = False
    End Sub
End Class

Public Class RotateDialog
    Inherits RememberedDialog

    Public Property AngleDegrees As Single

    Private numAngle As NumericUpDown

    Public Sub New()
        Me.Text = "Rotate Image"
        Me.FormBorderStyle = FormBorderStyle.FixedDialog
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.StartPosition = FormStartPosition.CenterParent
        Me.ClientSize = New Size(250, 105)

        Dim lblAngle As New Label() With {.Text = "Angle (degrees):", .Location = New Point(12, 18), .AutoSize = True}
        numAngle = New NumericUpDown() With {
            .Location = New Point(125, 15),
            .Width = 110,
            .DecimalPlaces = 1,
            .Increment = 1D,
            .Minimum = -360D,
            .Maximum = 360D,
            .Value = 0D
        }

        Dim btnOK As New Button() With {.Text = "Rotate", .DialogResult = DialogResult.OK, .Location = New Point(48, 60), .Width = 80}
        Dim btnCancel As New Button() With {.Text = "Cancel", .DialogResult = DialogResult.Cancel, .Location = New Point(138, 60), .Width = 80}

        Me.Controls.AddRange(New Control() {lblAngle, numAngle, btnOK, btnCancel})
        Me.AcceptButton = btnOK
        Me.CancelButton = btnCancel
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If Me.DialogResult = DialogResult.OK Then
            AngleDegrees = CSng(numAngle.Value)
        End If
        MyBase.OnFormClosing(e)
    End Sub
End Class

Public Class SkewDialog
    Inherits RememberedDialog

    Public Property ShearX As Single
    Public Property ShearY As Single
    Public Property WrapAroundEdges As Boolean

    Private numX As NumericUpDown
    Private numY As NumericUpDown
    Private wrapEdgesCheckBox As CheckBox
    Private btnOK As Button
    Private btnCancel As Button

    Public Sub New()
        Me.Text = "Skew"
        Me.FormBorderStyle = FormBorderStyle.FixedDialog
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.StartPosition = FormStartPosition.CenterParent
        Me.ClientSize = New Size(240, 150)

        Dim lblX As New Label() With {.Text = "Skew X:", .Location = New Point(10, 15), .AutoSize = True}
        numX = New NumericUpDown() With {.Location = New Point(80, 12), .Width = 120, .DecimalPlaces = 2, .Increment = 0.1, .Minimum = -5.0, .Maximum = 5.0, .Value = 0}

        Dim lblY As New Label() With {.Text = "Skew Y:", .Location = New Point(10, 45), .AutoSize = True}
        numY = New NumericUpDown() With {.Location = New Point(80, 42), .Width = 120, .DecimalPlaces = 2, .Increment = 0.1, .Minimum = -5.0, .Maximum = 5.0, .Value = 0}

        wrapEdgesCheckBox = New CheckBox() With {
            .Text = "Wrap content around edges",
            .Location = New Point(10, 75),
            .AutoSize = True,
            .Checked = True
        }

        btnOK = New Button() With {.Text = "OK", .DialogResult = DialogResult.OK, .Location = New Point(40, 108), .Width = 80}
        btnCancel = New Button() With {.Text = "Cancel", .DialogResult = DialogResult.Cancel, .Location = New Point(130, 108), .Width = 80}

        Me.Controls.AddRange(New Control() {lblX, numX, lblY, numY, wrapEdgesCheckBox, btnOK, btnCancel})
        Me.AcceptButton = btnOK
        Me.CancelButton = btnCancel
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If Me.DialogResult = DialogResult.OK Then
            ShearX = CSng(numX.Value)
            ShearY = CSng(numY.Value)
            WrapAroundEdges = wrapEdgesCheckBox.Checked
        End If
        MyBase.OnFormClosing(e)
    End Sub
End Class

Public Class ShiftDialog
    Inherits RememberedDialog

    Public Property ShiftX As Integer
    Public Property ShiftY As Integer

    Private numX As NumericUpDown
    Private numY As NumericUpDown
    Private btnOK As Button
    Private btnCancel As Button

    Public Sub New()
        Me.Text = "Shift"
        Me.FormBorderStyle = FormBorderStyle.FixedDialog
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.StartPosition = FormStartPosition.CenterParent
        Me.ClientSize = New Size(220, 120)

        Dim lblX As New Label() With {.Text = "Shift X:", .Location = New Point(10, 15), .AutoSize = True}
        numX = New NumericUpDown() With {.Location = New Point(80, 12), .Width = 120, .Minimum = -5000, .Maximum = 5000, .Value = 0}

        Dim lblY As New Label() With {.Text = "Shift Y:", .Location = New Point(10, 45), .AutoSize = True}
        numY = New NumericUpDown() With {.Location = New Point(80, 42), .Width = 120, .Minimum = -5000, .Maximum = 5000, .Value = 0}

        btnOK = New Button() With {.Text = "OK", .DialogResult = DialogResult.OK, .Location = New Point(20, 80), .Width = 80}
        btnCancel = New Button() With {.Text = "Cancel", .DialogResult = DialogResult.Cancel, .Location = New Point(110, 80), .Width = 80}

        Me.Controls.AddRange(New Control() {lblX, numX, lblY, numY, btnOK, btnCancel})
        Me.AcceptButton = btnOK
        Me.CancelButton = btnCancel
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If Me.DialogResult = DialogResult.OK Then
            ShiftX = CInt(numX.Value)
            ShiftY = CInt(numY.Value)
        End If
        MyBase.OnFormClosing(e)
    End Sub
End Class

Public Enum PasteSizeMode
    Original
    NewSize
    Maximal
End Enum

Public Enum PastePlacement
    TopLeft
    Center
    Stretch
End Enum

' Asked by ProjectForm when a pasted image has a different resolution than
' the sprite's frames. The chosen values are stored in the frame-list history.
Public Class PasteDialog
    Inherits RememberedDialog

    Public Property SizeMode As PasteSizeMode = PasteSizeMode.NewSize
    Public Property Placement As PastePlacement = PastePlacement.Center

    Private gb_Size As GroupBox
    Private gb_placement As GroupBox
    Private rbOriginal As RadioButton
    Private rbNew As RadioButton
    Private rbMaximal As RadioButton
    Private rbTopLeft As RadioButton
    Private rbCenter As RadioButton
    Private rbStretch As RadioButton

    Public Sub New(originalSize As Size, pastedSize As Size)
        Me.Text = "Paste Image"
        Me.FormBorderStyle = FormBorderStyle.FixedDialog
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.StartPosition = FormStartPosition.CenterParent
        Me.ClientSize = New Size(320, 215)

        Dim info As New Label() With {
            .Location = New Point(12, 10),
            .Size = New Size(296, 32),
            .Text = "Frame: " & originalSize.Width & " x " & originalSize.Height &
                    "    Pasted: " & pastedSize.Width & " x " & pastedSize.Height
        }

        gb_Size = New GroupBox() With {
            .Name = "gb_Size",
            .Text = "Size",
            .Location = New Point(12, 48),
            .Size = New Size(140, 110)
        }
        rbOriginal = New RadioButton() With {.Text = "Original size", .Location = New Point(10, 22), .AutoSize = True}
        rbNew = New RadioButton() With {.Text = "New size", .Location = New Point(10, 48), .AutoSize = True, .Checked = True}
        rbMaximal = New RadioButton() With {.Text = "Maximal size", .Location = New Point(10, 74), .AutoSize = True}
        gb_Size.Controls.AddRange(New Control() {rbOriginal, rbNew, rbMaximal})

        gb_placement = New GroupBox() With {
            .Name = "gb_placement",
            .Text = "Placement",
            .Location = New Point(164, 48),
            .Size = New Size(144, 110)
        }
        rbTopLeft = New RadioButton() With {.Text = "Place at left-top", .Location = New Point(10, 22), .AutoSize = True}
        rbCenter = New RadioButton() With {.Text = "Place in center", .Location = New Point(10, 48), .AutoSize = True, .Checked = True}
        rbStretch = New RadioButton() With {.Text = "Stretch", .Location = New Point(10, 74), .AutoSize = True}
        gb_placement.Controls.AddRange(New Control() {rbTopLeft, rbCenter, rbStretch})

        Dim btnOK As New Button() With {.Text = "OK", .DialogResult = DialogResult.OK, .Location = New Point(140, 175), .Width = 80}
        Dim btnCancel As New Button() With {.Text = "Cancel", .DialogResult = DialogResult.Cancel, .Location = New Point(228, 175), .Width = 80}

        Me.Controls.AddRange(New Control() {info, gb_Size, gb_placement, btnOK, btnCancel})
        Me.AcceptButton = btnOK
        Me.CancelButton = btnCancel
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If Me.DialogResult = DialogResult.OK Then
            If rbOriginal.Checked Then
                SizeMode = PasteSizeMode.Original
            ElseIf rbMaximal.Checked Then
                SizeMode = PasteSizeMode.Maximal
            Else
                SizeMode = PasteSizeMode.NewSize
            End If

            If rbTopLeft.Checked Then
                Placement = PastePlacement.TopLeft
            ElseIf rbStretch.Checked Then
                Placement = PastePlacement.Stretch
            Else
                Placement = PastePlacement.Center
            End If
        End If

        MyBase.OnFormClosing(e)
    End Sub
End Class