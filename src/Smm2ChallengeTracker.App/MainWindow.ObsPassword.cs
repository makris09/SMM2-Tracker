using System.ComponentModel;
using System.Net.Http;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text.Json;
using System.Windows;
using Smm2ChallengeTracker.App.Services;

namespace Smm2ChallengeTracker.App;

public partial class MainWindow
{
    private readonly IObsPasswordStore _passwords;
    private string? _passwordTarget;

    private void BindObsPasswords()
    {
        ShowPasswordOptions(false);
        CourseObsAddress.TextChanged += (_, _) =>
        {
            // A password must never follow the user to a different OBS server.
            _passwordTarget = null;
            CourseObsPassword.Clear();
            ShowPasswordOptions(false);
        };
        CourseObsAddress.LostKeyboardFocus += (_, _) => LoadObsPassword();
        CourseObsPassword.PasswordChanged += (_, _) =>
        {
            if (ForgetObsPassword.Visibility == Visibility.Visible)
            {
                RememberObsPassword.Visibility = Visibility.Visible;
                RememberObsPassword.Content = Ui.ChangePassword;
                PasswordHint.Text = Ui.ChangeHint;
            }
        };
        LoadObsPassword();
    }

    private void ShowPasswordOptions(bool stored)
    {
        ForgetObsPassword.Visibility = stored ? Visibility.Visible : Visibility.Collapsed;
        RememberObsPassword.Visibility = stored ? Visibility.Collapsed : Visibility.Visible;
        RememberObsPassword.IsChecked = false;
        RememberObsPassword.Content = Ui.Remember;
        PasswordHint.Text = stored
            ? Ui.UsingPassword
            : Ui.PasswordHint;
    }

    private void LoadObsPassword()
    {
        var target = WindowsObsPasswords.Target(CourseObsAddress.Text.Trim());
        if (target == null || _passwordTarget == target) return;
        _passwordTarget = target;
        try
        {
            var stored = _passwords.Read(target);
            if (stored == null) return;
            CourseObsPassword.Password = stored;
            ShowPasswordOptions(true);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            PasswordHint.Text = Ui.EnterPassword;
        }
    }

    private void ForgetObsPassword_Click(object sender, RoutedEventArgs e)
    {
        if (_passwordTarget == null) return;
        try
        {
            _passwords.Delete(_passwordTarget);
            CourseObsPassword.Clear();
            ShowPasswordOptions(false);
            PasswordHint.Text = Ui.PasswordDeleted;
        }
        catch (Win32Exception)
        {
            PasswordHint.Text = Ui.ForgetFailed;
        }
    }

    private async Task ConnectObsAsync(string address)
    {
        var remember = RememberObsPassword.IsChecked == true;
        var target = WindowsObsPasswords.Target(address);
        var password = CourseObsPassword.Password;
        if (remember && target == null)
            throw new InvalidOperationException(Ui.PasswordAddress);
        if (remember && password.Length == 0)
            throw new InvalidOperationException(Ui.PasswordRequired);

        CourseObsAddress.IsEnabled = CourseObsPassword.IsEnabled = PasswordOptions.IsEnabled = false;
        try
        {
            await _courseObs.ConnectAsync(address, password);
            if (!remember || target == null) return;
            if (!_courseObs.UsedPassword)
            {
                PasswordHint.Text = Ui.PasswordSkipped;
                return;
            }

            try
            {
                _passwords.Save(target, password);
                _passwordTarget = target;
                ShowPasswordOptions(true);
            }
            catch (Exception ex) when (ex is Win32Exception or ArgumentException)
            {
                PasswordHint.Text = Ui.PasswordFailed;
            }
        }
        catch (Exception ex) when (ex is WebSocketException or SocketException or HttpRequestException or OperationCanceledException)
        {
            throw new InvalidOperationException(
                Ui.ObsFailed, ex);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException)
        {
            throw new InvalidOperationException(Ui.ObsResponse, ex);
        }
        finally
        {
            CourseObsAddress.IsEnabled = CourseObsPassword.IsEnabled = PasswordOptions.IsEnabled = true;
        }
    }
}
