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

    public static Border CreateCollapsibleSection(
        string title, string description, bool expanded, params View[] content)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentNullException.ThrowIfNull(content);

        var toggle = new Button
        {
            Text = $"{title}  {(expanded ? "−" : "+")}",
            FontSize = 16,
            FontAttributes = FontAttributes.Bold,
            HorizontalOptions = LayoutOptions.Fill,
            Padding = new Thickness(8, 6)
        };
        toggle.SetDynamicResource(VisualElement.StyleProperty, "FoGhostButtonStyle");

        var caption = new Label
        {
            Text = description,
            FontSize = 12,
            LineBreakMode = LineBreakMode.WordWrap
        };
        caption.SetDynamicResource(VisualElement.StyleProperty, "TextCaption");

        var body = new VerticalStackLayout { Spacing = 9, IsVisible = expanded };
        body.Children.Add(caption);
        foreach (var view in content)
        {
            ArgumentNullException.ThrowIfNull(view);
            body.Children.Add(view);
        }

        toggle.Clicked += (_, _) =>
        {
            body.IsVisible = !body.IsVisible;
            toggle.Text = $"{title}  {(body.IsVisible ? "−" : "+")}";
        };

        var card = new Border
        {
            Padding = new Thickness(12),
            Content = new VerticalStackLayout { Spacing = 8, Children = { toggle, body } }
        };
        card.SetDynamicResource(VisualElement.StyleProperty, "FoCardFrameStyle");
        return card;
    }

}
