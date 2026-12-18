using System.Windows;
using System.Windows.Controls;

namespace RequestManagement.LabelPrinter.Controls;

public partial class AutoSizedTextBlock : UserControl
{
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(
            nameof(TextValue),
            typeof(string),
            typeof(AutoSizedTextBlock),
            new PropertyMetadata(string.Empty, OnTextChanged));

    public string TextValue
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public double MinFontSize { get; set; } = 20;
    public double MaxFontSize { get; set; } = 100;

    public AutoSizedTextBlock()
    {
        InitializeComponent();
        SizeChanged += (_, _) => AdjustFontSize();
        DataContextChanged += (_, _) => AdjustFontSize();
    }

    public void Adjust() => AdjustFontSize();

    private static void OnTextChanged(
        DependencyObject dependencyObject,
        DependencyPropertyChangedEventArgs args)
    {
        if (dependencyObject is AutoSizedTextBlock control && control.IsLoaded)
        {
            control.AdjustFontSize();
        }
    }

    private void UserControl_Loaded(object sender, RoutedEventArgs e) =>
        AdjustFontSize();

    private void AdjustFontSize()
    {
        if (string.IsNullOrWhiteSpace(TextValue) || ActualWidth <= 0 || Height <= 0)
        {
            return;
        }

        var low = MinFontSize;
        var high = MaxFontSize;
        var bestSize = MinFontSize;

        while (high - low > 0.5)
        {
            var middle = (low + high) / 2;
            Text.FontSize = middle;
            Text.Measure(new Size(ActualWidth, double.PositiveInfinity));

            if (Text.DesiredSize.Height <= Height)
            {
                bestSize = middle;
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        Text.FontSize = bestSize;
    }
}
