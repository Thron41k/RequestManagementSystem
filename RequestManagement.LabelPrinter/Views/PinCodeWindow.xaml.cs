using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using RequestManagement.LabelPrinter.Services;

namespace RequestManagement.LabelPrinter.Views;

public enum PinCodeMode
{
    Enter,
    Create
}

public partial class PinCodeWindow : Window
{
    private readonly PinCodeMode _mode;

    public PinCodeWindow(PinCodeMode mode)
    {
        InitializeComponent();
        _mode = mode;

        DataObject.AddPastingHandler(PinInput, OnPaste);
        DataObject.AddPastingHandler(ConfirmationInput, OnPaste);

        if (mode == PinCodeMode.Create)
        {
            Title = "Создание PIN-кода";
            HeadingText.Text = "Создайте PIN-код";
            DescriptionText.Text =
                $"Придумайте PIN из {SavedCredentialsStore.MinimumPinLength}–{Services.SavedCredentialsStore.MaximumPinLength} цифр. Он будет защищать сохранённые логин и пароль.";
            ConfirmationPanel.Visibility = Visibility.Visible;
            Height = 300;
        }
        else
        {
            Title = "Быстрый ввод";
            HeadingText.Text = "Введите PIN-код";
            DescriptionText.Text = "PIN-код разблокирует сохранённую пару логина и пароля.";
            Height = 230;
        }

        Loaded += (_, _) => PinInput.Focus();
    }

    public string Pin => PinInput.Password;

    private void PinInput_OnPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        e.Handled = !e.Text.All(char.IsAsciiDigit);
    }

    private static void OnPaste(object sender, DataObjectPastingEventArgs e)
    {
        if (!e.SourceDataObject.GetDataPresent(DataFormats.Text, true) ||
            e.SourceDataObject.GetData(DataFormats.Text) is not string text ||
            !text.All(char.IsAsciiDigit))
        {
            e.CancelCommand();
        }
    }

    private void ContinueButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (!Services.SavedCredentialsStore.IsValidPin(PinInput.Password))
        {
            ErrorText.Text =
                $"PIN-код должен содержать от {Services.SavedCredentialsStore.MinimumPinLength} до {Services.SavedCredentialsStore.MaximumPinLength} цифр.";
            PinInput.Focus();
            return;
        }

        if (_mode == PinCodeMode.Create &&
            !string.Equals(PinInput.Password, ConfirmationInput.Password, StringComparison.Ordinal))
        {
            ErrorText.Text = "Введённые PIN-коды не совпадают.";
            ConfirmationInput.Clear();
            ConfirmationInput.Focus();
            return;
        }

        DialogResult = true;
    }
}
