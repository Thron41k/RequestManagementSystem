using System.Windows;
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
            Title = "Сохранение учётной записи";
            HeadingText.Text = "Сохранить учётную запись";
            DescriptionText.Text =
                $"Укажите название профиля и создайте отдельный PIN из {SavedCredentialsStore.MinimumPinLength}–{SavedCredentialsStore.MaximumPinLength} цифр.";
            AccountNamePanel.Visibility = Visibility.Visible;
            ConfirmationPanel.Visibility = Visibility.Visible;
            Height = 370;
        }
        else
        {
            Title = "Проверка PIN-кода";
            HeadingText.Text = "Введите PIN-код";
            DescriptionText.Text = "PIN-код разблокирует выбранную учётную запись.";
            Height = 260;
        }

        Loaded += (_, _) =>
        {
            if (mode == PinCodeMode.Create)
            {
                AccountNameInput.Focus();
            }
            else
            {
                PinInput.Focus();
            }
        };
    }

    public string Pin => PinInput.Password;

    public string AccountName => AccountNameInput.Text.Trim();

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
        if (_mode == PinCodeMode.Create &&
            !SavedCredentialsStore.IsValidAccountName(AccountName))
        {
            ErrorText.Text =
                $"Введите название длиной до {SavedCredentialsStore.MaximumAccountNameLength} символов.";
            AccountNameInput.Focus();
            return;
        }

        if (!SavedCredentialsStore.IsValidPin(PinInput.Password))
        {
            ErrorText.Text =
                $"PIN-код должен содержать от {SavedCredentialsStore.MinimumPinLength} до {SavedCredentialsStore.MaximumPinLength} цифр.";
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
