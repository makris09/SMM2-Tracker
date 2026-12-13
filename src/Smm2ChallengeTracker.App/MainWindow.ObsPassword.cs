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
                RememberObsPassword.Content = "저장한 암호 변경";
                PasswordHint.Text = "체크하면 다음 연결에 성공했을 때 바뀝니다.";
            }
        };
        LoadObsPassword();
    }

    private void ShowPasswordOptions(bool stored)
    {
        ForgetObsPassword.Visibility = stored ? Visibility.Visible : Visibility.Collapsed;
        RememberObsPassword.Visibility = stored ? Visibility.Collapsed : Visibility.Visible;
        RememberObsPassword.IsChecked = false;
        RememberObsPassword.Content = "이 PC에 암호 기억";
        PasswordHint.Text = stored
            ? "이 주소에 저장한 암호를 사용합니다."
            : "체크하면 OBS 인증 후 Windows 자격 증명 관리자에 저장합니다.";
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
            PasswordHint.Text = "저장한 암호를 읽지 못했습니다. 암호를 직접 입력하세요.";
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
            PasswordHint.Text = "이 주소에 저장한 암호를 삭제했습니다.";
        }
        catch (Win32Exception)
        {
            PasswordHint.Text = "암호를 삭제하지 못했습니다. Windows 자격 증명 관리자를 확인하세요.";
        }
    }

    private async Task ConnectObsAsync(string address)
    {
        var remember = RememberObsPassword.IsChecked == true;
        var target = WindowsObsPasswords.Target(address);
        var password = CourseObsPassword.Password;
        if (remember && target == null)
            throw new InvalidOperationException("암호를 기억하려면 OBS 서버 주소를 확인하세요.");
        if (remember && password.Length == 0)
            throw new InvalidOperationException("기억할 암호를 입력하거나 암호 기억을 해제하세요.");

        CourseObsAddress.IsEnabled = CourseObsPassword.IsEnabled = PasswordOptions.IsEnabled = false;
        try
        {
            await _courseObs.ConnectAsync(address, password);
            if (!remember || target == null) return;
            if (!_courseObs.UsedPassword)
            {
                PasswordHint.Text = "OBS에서 암호를 요청하지 않아 저장하지 않았습니다.";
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
                PasswordHint.Text = "OBS에 연결했습니다. 암호는 저장하지 못했습니다.";
            }
        }
        catch (Exception ex) when (ex is WebSocketException or SocketException or HttpRequestException or OperationCanceledException)
        {
            throw new InvalidOperationException(
                "OBS에 연결하지 못했습니다. OBS와 WebSocket 서버가 켜져 있는지, 주소와 포트가 맞는지 확인해 주세요.", ex);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException)
        {
            throw new InvalidOperationException("OBS 응답을 읽지 못했습니다. WebSocket 서버 주소와 포트를 확인해 주세요.", ex);
        }
        finally
        {
            CourseObsAddress.IsEnabled = CourseObsPassword.IsEnabled = PasswordOptions.IsEnabled = true;
        }
    }
}
