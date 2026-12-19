namespace RequestManagement.WpfClient.ViewModels;

public sealed class LoginSucceededEventArgs(string login, string password) : EventArgs
{
    public string Login { get; } = login;
    public string Password { get; } = password;
}
