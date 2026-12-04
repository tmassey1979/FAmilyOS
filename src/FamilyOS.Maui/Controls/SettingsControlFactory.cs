namespace FamilyOS.Maui.Controls;

using Microsoft.Maui.Controls;


/// <summary>Consistent, accessible row layouts for settings controls.</summary>
public static class SettingsControlFactory
{
    public static Grid CreateSwitchRow(string labelText, Switch toggle)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(labelText);
        ArgumentNullException.ThrowIfNull(toggle);

        var label = new Label
        {
            Text = labelText,
            VerticalOptions = LayoutOptions.Center,
            HorizontalOptions = LayoutOptions.Fill,
            LineBreakMode = LineBreakMode.WordWrap
        };
        label.SetDynamicResource(VisualElement.StyleProperty, "TextBody");

        var row = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 12,
            VerticalOptions = LayoutOptions.Center,
            Children = { label, toggle }
        };
        Grid.SetColumn(toggle, 1);
        return row;
    }

    public static VerticalStackLayout CreateTimePickerField(string labelText, TimePicker picker)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(labelText);
        ArgumentNullException.ThrowIfNull(picker);

        var label = new Label { Text = labelText, FontSize = 13 };
        label.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");
        return new VerticalStackLayout
        {
            Spacing = 4,
            Children = { label, picker }
        };
    }
}
