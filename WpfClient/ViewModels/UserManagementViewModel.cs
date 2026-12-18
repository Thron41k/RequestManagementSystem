using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RequestManagement.Common.Models.Enums;
using RequestManagement.WpfClient.Models;
using RequestManagement.WpfClient.Services;
using RequestManagement.WpfClient.Services.Interfaces;

namespace RequestManagement.WpfClient.ViewModels;

public partial class UserManagementViewModel : ObservableObject
{
    private readonly IUserManagementService _userService;
    private readonly AuthTokenStore _tokenStore;

    [ObservableProperty]
    private ObservableCollection<UserAccountInfo> _users = [];

    [ObservableProperty]
    private UserAccountInfo? _selectedUser;

    [ObservableProperty]
    private string _login = string.Empty;

    [ObservableProperty]
    private string _password = string.Empty;

    [ObservableProperty]
    private UserRole _selectedRole = UserRole.User;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    public IReadOnlyList<UserRoleOption> Roles { get; } =
    [
        new(UserRole.Administrator, "Администратор"),
        new(UserRole.User, "Пользователь"),
        new(UserRole.Observer, "Наблюдатель")
    ];

    public event EventHandler? PasswordCleared;

    public UserManagementViewModel(
        IUserManagementService userService,
        AuthTokenStore tokenStore)
    {
        _userService = userService ?? throw new ArgumentNullException(nameof(userService));
        _tokenStore = tokenStore ?? throw new ArgumentNullException(nameof(tokenStore));
    }

    partial void OnSelectedUserChanged(UserAccountInfo? value)
    {
        if (value is null)
        {
            return;
        }

        Login = value.Login;
        SelectedRole = value.Role;
        ClearPassword();
        StatusMessage = $"Выбрана учетная запись «{value.Login}».";
    }

    public async Task LoadAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        StatusMessage = "Загрузка учетных записей...";

        try
        {
            var users = await _userService.GetUsersAsync();
            Users = new ObservableCollection<UserAccountInfo>(users);
            StatusMessage = $"Учетных записей: {Users.Count}.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Не удалось загрузить учетные записи: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task AddUser()
    {
        if (IsBusy)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(Login))
        {
            StatusMessage = "Укажите логин.";
            return;
        }

        if (string.IsNullOrWhiteSpace(Password) || Password.Length < 8)
        {
            StatusMessage = "Для новой учетной записи задайте пароль не короче 8 символов.";
            return;
        }

        IsBusy = true;

        try
        {
            await _userService.CreateUserAsync(Login.Trim(), Password, SelectedRole);
            await ReloadUsersAsync();
            ClearEditor();
            StatusMessage = "Учетная запись успешно создана.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Не удалось создать учетную запись: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task UpdateUser()
    {
        if (IsBusy)
        {
            return;
        }

        if (SelectedUser is null)
        {
            StatusMessage = "Выберите учетную запись для изменения.";
            return;
        }

        if (string.IsNullOrWhiteSpace(Login))
        {
            StatusMessage = "Укажите логин.";
            return;
        }

        if (!string.IsNullOrEmpty(Password) && Password.Length < 8)
        {
            StatusMessage = "Новый пароль должен содержать не менее 8 символов.";
            return;
        }

        var userId = SelectedUser.Id;
        IsBusy = true;

        try
        {
            await _userService.UpdateUserAsync(
                userId,
                Login.Trim(),
                Password,
                SelectedRole);

            await ReloadUsersAsync(userId);
            ClearPassword();
            StatusMessage = "Изменения учетной записи сохранены. Пользователю потребуется войти повторно.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Не удалось сохранить изменения: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task DeleteUser()
    {
        if (IsBusy)
        {
            return;
        }

        if (SelectedUser is null)
        {
            StatusMessage = "Выберите учетную запись для удаления.";
            return;
        }

        if (SelectedUser.Id == _tokenStore.GetUserId())
        {
            StatusMessage = "Нельзя удалить собственную учетную запись.";
            return;
        }

        var user = SelectedUser;
        var confirmation = MessageBox.Show(
            $"Удалить учетную запись «{user.Login}»?\nДействие нельзя отменить.",
            "Удаление учетной записи",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirmation != MessageBoxResult.Yes)
        {
            return;
        }

        IsBusy = true;

        try
        {
            await _userService.DeleteUserAsync(user.Id);
            await ReloadUsersAsync();
            ClearEditor();
            StatusMessage = $"Учетная запись «{user.Login}» удалена.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Не удалось удалить учетную запись: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task Refresh()
    {
        await LoadAsync();
    }

    [RelayCommand]
    private void ClearEditor()
    {
        SelectedUser = null;
        Login = string.Empty;
        SelectedRole = UserRole.User;
        ClearPassword();
    }

    private async Task ReloadUsersAsync(int? selectUserId = null)
    {
        var users = await _userService.GetUsersAsync();
        Users = new ObservableCollection<UserAccountInfo>(users);

        SelectedUser = selectUserId is null
            ? null
            : Users.FirstOrDefault(user => user.Id == selectUserId.Value);
    }

    private void ClearPassword()
    {
        Password = string.Empty;
        PasswordCleared?.Invoke(this, EventArgs.Empty);
    }
}
