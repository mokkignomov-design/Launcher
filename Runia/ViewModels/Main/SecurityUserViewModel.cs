using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Runia.Services.Common;
using Runia.Services.Auth;
using Runia.Services.Core.Infrastructure.Network.Clients;
using Runia.Localization;
using System.Globalization;
using System.Text.Json;
using System.Diagnostics;
using System.Net;

namespace Runia.ViewModels.Main
{
    public partial class SecurityUserViewModel : ObservableObject
    {
        private readonly IDialogService _dialog;
        private readonly ILogger<SecurityUserViewModel> _logger;
        private readonly AuthClient _authClient;
        private readonly UserClient _userClient;
        private readonly AuthService _authService;
        private readonly UserViewModel _profileViewModel;

        public SecurityUserViewModel(
            IDialogService dialog,
            ILogger<SecurityUserViewModel> logger,
            AuthClient authClient,
            UserClient userClient,
            AuthService authService,
            UserViewModel profileViewModel)
        {
            _dialog = dialog;
            _logger = logger;
            _authClient = authClient;
            _userClient = userClient;
            _authService = authService;
            _profileViewModel = profileViewModel;

            _logger.LogInformation("[SecurityUserViewModel] Initializing...");
            _ = InitializeAsync();
        }

        [ObservableProperty] private string primaryEmail = string.Empty;
        [ObservableProperty] private string originalEmail = string.Empty;
        [ObservableProperty] private string accountError = string.Empty;
        [ObservableProperty] private bool isEmailChangeFormOpen;
        [ObservableProperty] private int emailChangeStep = 1;
        [ObservableProperty] private string newEmail = string.Empty;
        [ObservableProperty] private string currentPassword = string.Empty;
        [ObservableProperty] private string emailChangeCode = string.Empty;
        [ObservableProperty] private bool isRequestingEmailChange;
        [ObservableProperty] private bool isConfirmingEmailChange;
        [ObservableProperty] private string emailChangeError = string.Empty;
        [ObservableProperty] private string emailChangeMessage = string.Empty;
        [ObservableProperty] private int activeSessions;
        [ObservableProperty] private bool isLoadingSessions;
        [ObservableProperty] private bool isSessionCountAvailable;
        [ObservableProperty] private string sessionsError = string.Empty;
        [ObservableProperty] private List<SessionInfo> sessions = [];
        [ObservableProperty] private string resetEmail = string.Empty;
        [ObservableProperty] private string resetCode = string.Empty;
        [ObservableProperty] private string newPassword = string.Empty;
        [ObservableProperty] private string confirmPassword = string.Empty;
        [ObservableProperty] private bool isRequestingResetCode;
        [ObservableProperty] private bool isChangingPassword;
        [ObservableProperty] private int passwordResetStep = 1;

        public bool IsEmailChangeBusy => IsRequestingEmailChange || IsConfirmingEmailChange;
        public bool IsPasswordResetBusy => IsRequestingResetCode || IsChangingPassword;
        [ObservableProperty] private string passwordResetError = string.Empty;
        [ObservableProperty] private string passwordResetMessage = string.Empty;

        public bool IsPasswordResetEmailStep => PasswordResetStep == 1;
        public bool IsPasswordResetCodeStep => PasswordResetStep == 2;
        public bool IsPasswordResetPasswordStep => PasswordResetStep == 3;
        public bool IsEmailChangeDetailsStep => EmailChangeStep == 1;
        public bool IsEmailChangeConfirmationStep => EmailChangeStep == 2;
        public string OriginalEmailDisplay => string.IsNullOrWhiteSpace(OriginalEmail)
            ? LocalizationService.Instance.GetString("Security_UnknownEmail")
            : OriginalEmail;
        public bool HasAccountError => !string.IsNullOrWhiteSpace(AccountError);
        public bool HasEmailChangeError => !string.IsNullOrWhiteSpace(EmailChangeError);
        public bool HasEmailChangeMessage => !string.IsNullOrWhiteSpace(EmailChangeMessage);
        public bool HasPasswordResetError => !string.IsNullOrWhiteSpace(PasswordResetError);
        public bool HasPasswordResetMessage => !string.IsNullOrWhiteSpace(PasswordResetMessage);

        partial void OnIsRequestingEmailChangeChanged(bool value) => OnPropertyChanged(nameof(IsEmailChangeBusy));
        partial void OnIsConfirmingEmailChangeChanged(bool value) => OnPropertyChanged(nameof(IsEmailChangeBusy));
        partial void OnIsRequestingResetCodeChanged(bool value) => OnPropertyChanged(nameof(IsPasswordResetBusy));
        partial void OnIsChangingPasswordChanged(bool value) => OnPropertyChanged(nameof(IsPasswordResetBusy));
        partial void OnAccountErrorChanged(string value) => OnPropertyChanged(nameof(HasAccountError));
        partial void OnOriginalEmailChanged(string value) => OnPropertyChanged(nameof(OriginalEmailDisplay));
        partial void OnEmailChangeErrorChanged(string value) => OnPropertyChanged(nameof(HasEmailChangeError));
        partial void OnEmailChangeMessageChanged(string value) => OnPropertyChanged(nameof(HasEmailChangeMessage));
        partial void OnPasswordResetErrorChanged(string value) => OnPropertyChanged(nameof(HasPasswordResetError));
        partial void OnPasswordResetMessageChanged(string value) => OnPropertyChanged(nameof(HasPasswordResetMessage));

        partial void OnPasswordResetStepChanged(int value)
        {
            OnPropertyChanged(nameof(IsPasswordResetEmailStep));
            OnPropertyChanged(nameof(IsPasswordResetCodeStep));
            OnPropertyChanged(nameof(IsPasswordResetPasswordStep));
        }

        partial void OnEmailChangeStepChanged(int value)
        {
            OnPropertyChanged(nameof(IsEmailChangeDetailsStep));
            OnPropertyChanged(nameof(IsEmailChangeConfirmationStep));
        }

        private async Task InitializeAsync()
        {
            await LoadAccountAsync();
            await LoadSessionsAsync();
        }

        private async Task LoadAccountAsync()
        {
            try
            {
                var result = await _userClient.GetCurrentUserProfileAsync();
                if (!result.IsSuccess || result.Data is null)
                {
                    AccountError = result.ErrorMessage ?? LocalizationService.Instance.GetString("Security_AccountLoadError");
                    return;
                }

                PrimaryEmail = string.IsNullOrWhiteSpace(result.Data.PrimaryEmail)
                    ? LocalizationService.Instance.GetString("Security_UnknownEmail")
                    : result.Data.PrimaryEmail;
                OriginalEmail = !string.IsNullOrWhiteSpace(result.Data.OriginalEmail)
                    ? result.Data.OriginalEmail
                    : _profileViewModel.OriginalEmail;

                _profileViewModel.OriginalEmail = OriginalEmail;
                _profileViewModel.PrimaryEmail = PrimaryEmail;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to load account details");
                AccountError = LocalizationService.Instance.GetString("Security_AccountLoadError");
            }
        }

        [RelayCommand]
        private void StartEmailChange()
        {
            NewEmail = string.Empty;
            CurrentPassword = string.Empty;
            EmailChangeCode = string.Empty;
            EmailChangeError = string.Empty;
            EmailChangeMessage = string.Empty;
            EmailChangeStep = 1;
            IsEmailChangeFormOpen = true;
        }

        [RelayCommand]
        private void CancelEmailChange()
        {
            IsEmailChangeFormOpen = false;
            NewEmail = string.Empty;
            CurrentPassword = string.Empty;
            EmailChangeCode = string.Empty;
            EmailChangeError = string.Empty;
            EmailChangeMessage = string.Empty;
            EmailChangeStep = 1;
        }

        [RelayCommand]
        private void BackToEmailChangeDetails()
        {
            EmailChangeError = string.Empty;
            EmailChangeMessage = string.Empty;
            EmailChangeCode = string.Empty;
            CurrentPassword = string.Empty;
            EmailChangeStep = 1;
        }

        [RelayCommand]
        private async Task RequestEmailChangeCodeAsync()
        {
            EmailChangeError = string.Empty;
            EmailChangeMessage = string.Empty;
            if (string.IsNullOrWhiteSpace(NewEmail) || string.IsNullOrWhiteSpace(CurrentPassword))
            {
                EmailChangeError = LocalizationService.Instance.GetString("Security_EmailChangeInputError");
                return;
            }

            IsRequestingEmailChange = true;
            try
            {
                var result = await _authClient.RequestEmailChangeAsync(NewEmail.Trim(), CurrentPassword);
                if (!result.IsSuccess)
                {
                    EmailChangeError = result.ErrorMessage ?? LocalizationService.Instance.GetString("Security_EmailChangeRequestError");
                    return;
                }

                CurrentPassword = string.Empty;
                EmailChangeCode = string.Empty;
                EmailChangeStep = 2;
                EmailChangeMessage = string.IsNullOrWhiteSpace(result.Data?.Message)
                    ? LocalizationService.Instance.Format("Security_EmailChangeSentTo", NewEmail.Trim())
                    : result.Data.Message;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to request account email change");
                EmailChangeError = LocalizationService.Instance.GetString("Security_EmailChangeRequestError");
            }
            finally
            {
                IsRequestingEmailChange = false;
            }
        }

        [RelayCommand]
        private async Task ConfirmEmailChangeAsync()
        {
            EmailChangeError = string.Empty;
            EmailChangeMessage = string.Empty;
            var code = EmailChangeCode.Trim();
            if (code.Length != 6 || code.Any(character => character < '0' || character > '9'))
            {
                EmailChangeError = LocalizationService.Instance.GetString("Security_EmailChangeCodeError");
                return;
            }

            IsConfirmingEmailChange = true;
            var requestedEmail = NewEmail.Trim();
            try
            {
                var result = await _authClient.ConfirmEmailChangeAsync(code);
                if (!result.IsSuccess || result.Data is null)
                {
                    EmailChangeError = result.ErrorMessage ?? LocalizationService.Instance.GetString("Security_EmailChangeFailure");
                    return;
                }

                await _authService.ReplaceTokensAsync(result.Data);
                var profileResult = await _userClient.GetCurrentUserProfileAsync();
                IsEmailChangeFormOpen = false;
                EmailChangeCode = string.Empty;
                CurrentPassword = string.Empty;
                EmailChangeStep = 1;

                if (profileResult.IsSuccess && profileResult.Data is not null)
                {
                    PrimaryEmail = string.IsNullOrWhiteSpace(profileResult.Data.PrimaryEmail)
                        ? requestedEmail
                        : profileResult.Data.PrimaryEmail;
                    if (!string.IsNullOrWhiteSpace(profileResult.Data.OriginalEmail))
                        OriginalEmail = profileResult.Data.OriginalEmail;
                    AccountError = string.Empty;
                    EmailChangeMessage = LocalizationService.Instance.GetString("Security_EmailChangeSuccess");
                }
                else
                {
                    PrimaryEmail = requestedEmail;
                    EmailChangeMessage = LocalizationService.Instance.GetString("Security_EmailChangeProfileRefreshError");
                    _logger.LogWarning("Email change was confirmed, but the current profile could not be refreshed: {Error}", profileResult.ErrorMessage);
                }

                _profileViewModel.PrimaryEmail = PrimaryEmail;
                _profileViewModel.OriginalEmail = OriginalEmail;

                NewEmail = string.Empty;
                await LoadSessionsAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to confirm account email change");
                EmailChangeError = LocalizationService.Instance.GetString("Security_EmailChangeFailure");
            }
            finally
            {
                IsConfirmingEmailChange = false;
            }
        }

        [RelayCommand]
        private async Task LoadSessionsAsync()
        {
            IsLoadingSessions = true;
            IsSessionCountAvailable = false;
            SessionsError = string.Empty;
            try
            {
                var result = await _authClient.GetSessionsAsync();
                if (!result.IsSuccess)
                {
                    SessionsError = result.ErrorMessage ?? LocalizationService.Instance.GetString("Security_SessionsLoadError");
                    _logger.LogWarning("GET /api/auth/sessions failed: {Error}", SessionsError);
                    Debug.WriteLine($"[SecurityUserViewModel] GET /api/auth/sessions failed: {SessionsError}");
                    return;
                }

                var sessionArray = FindSessionArray(result.Data);
                if (sessionArray is null)
                {
                    SessionsError = LocalizationService.Instance.GetString("Security_SessionsResponseShapeError");
                    var shape = DescribeSessionShape(result.Data);
                    _logger.LogWarning("GET /api/auth/sessions returned an unsupported response shape: {Shape}", shape);
                    Debug.WriteLine($"[SecurityUserViewModel] GET /api/auth/sessions response shape: {shape}");
                    return;
                }

                var loadedSessions = new List<SessionInfo>();
                var invalidItems = 0;
                foreach (var item in sessionArray.Value.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object
                        || !TryReadSessionId(item, out var sessionId))
                    {
                        invalidItems++;
                        continue;
                    }

                    loadedSessions.Add(new SessionInfo
                    {
                        SessionId = sessionId,
                        DeviceName = FormatDeviceName(item),
                        Location = GetReadableLocation(item),
                        LastActive = FormatLastActive(
                            ReadString(item, "lastActive", "lastUsedAt"),
                            ReadString(item, "createdAt")),
                        IsCurrent = ReadBoolean(item, "isCurrent")
                    });
                }

                if (invalidItems > 0 && loadedSessions.Count == 0)
                {
                    SessionsError = LocalizationService.Instance.GetString("Security_SessionsParseError");
                    var shape = DescribeSessionShape(result.Data);
                    _logger.LogWarning("GET /api/auth/sessions records could not be parsed: {Shape}", shape);
                    Debug.WriteLine($"[SecurityUserViewModel] GET /api/auth/sessions records could not be parsed: {shape}");
                    return;
                }

                Sessions = loadedSessions;
                ActiveSessions = loadedSessions.Count;
                IsSessionCountAvailable = invalidItems == 0;
                _logger.LogInformation("GET /api/auth/sessions returned {Count} parseable sessions.", loadedSessions.Count);
                Debug.WriteLine($"[SecurityUserViewModel] GET /api/auth/sessions returned {loadedSessions.Count} parseable sessions.");
                if (invalidItems > 0)
                {
                    SessionsError = LocalizationService.Instance.Format("Security_SessionsSkippedItems", invalidItems);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to load account sessions");
                SessionsError = LocalizationService.Instance.GetString("Security_SessionsLoadError");
            }
            finally
            {
                IsLoadingSessions = false;
            }
        }

        [RelayCommand]
        private async Task RequestResetCodeAsync()
        {
            PasswordResetError = string.Empty;
            PasswordResetMessage = string.Empty;

            if (string.IsNullOrWhiteSpace(ResetEmail))
            {
                PasswordResetError = LocalizationService.Instance.GetString("Security_ResetEmailRequired");
                return;
            }

            IsRequestingResetCode = true;
            try
            {
                var result = await _authClient.RequestPasswordResetAsync(ResetEmail.Trim());
                if (!result.IsSuccess)
                {
                    PasswordResetError = result.ErrorMessage ?? LocalizationService.Instance.GetString("Security_ResetCodeSendError");
                    return;
                }

                ResetCode = string.Empty;
                NewPassword = string.Empty;
                ConfirmPassword = string.Empty;
                PasswordResetStep = 2;
                PasswordResetMessage = LocalizationService.Instance.Format("Security_ResetCodeSentTo", ResetEmail.Trim());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to request password reset code");
                PasswordResetError = LocalizationService.Instance.GetString("Security_ResetCodeSendError");
            }
            finally
            {
                IsRequestingResetCode = false;
            }
        }

        [RelayCommand]
        private void ContinueToNewPassword()
        {
            PasswordResetError = string.Empty;
            PasswordResetMessage = string.Empty;
            if (string.IsNullOrWhiteSpace(ResetCode))
            {
                PasswordResetError = LocalizationService.Instance.GetString("Security_ResetCodeRequired");
                return;
            }

            PasswordResetStep = 3;
        }

        [RelayCommand]
        private void BackToResetEmail()
        {
            PasswordResetError = string.Empty;
            PasswordResetMessage = string.Empty;
            PasswordResetStep = 1;
        }

        [RelayCommand]
        private void BackToResetCode()
        {
            PasswordResetError = string.Empty;
            PasswordResetMessage = string.Empty;
            PasswordResetStep = 2;
        }

        [RelayCommand]
        private async Task ChangePasswordAsync()
        {
            PasswordResetError = string.Empty;
            PasswordResetMessage = string.Empty;

            if (string.IsNullOrWhiteSpace(ResetCode))
            {
                PasswordResetError = LocalizationService.Instance.GetString("Security_ResetCodeStepRequired");
                return;
            }

            if (string.IsNullOrWhiteSpace(NewPassword) || NewPassword != ConfirmPassword)
            {
                PasswordResetError = LocalizationService.Instance.GetString("Security_ResetPasswordValidation");
                return;
            }

            IsChangingPassword = true;
            try
            {
                var result = await _authClient.ConfirmPasswordResetAsync(ResetEmail.Trim(), ResetCode.Trim(), NewPassword);
                if (!result.IsSuccess)
                {
                    if (IsInvalidResetCodeError(result.ErrorMessage))
                    {
                        PasswordResetStep = 2;
                        PasswordResetError = LocalizationService.Instance.GetString("Security_ResetCodeInvalid");
                    }
                    else
                    {
                        PasswordResetError = result.ErrorMessage ?? LocalizationService.Instance.GetString("Security_ResetPasswordFailure");
                    }
                    return;
                }

                _dialog.ShowMessage(
                    LocalizationService.Instance.GetString("Security_ResetPasswordSuccess"),
                    LocalizationService.Instance.GetString("Security_PasswordReset"));
                ResetCode = string.Empty;
                NewPassword = string.Empty;
                ConfirmPassword = string.Empty;
                ResetEmail = string.Empty;
                PasswordResetStep = 1;
                PasswordResetMessage = LocalizationService.Instance.GetString("Security_ResetPasswordSuccess");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to change password");
                PasswordResetError = LocalizationService.Instance.GetString("Security_ResetPasswordFailure");
            }
            finally
            {
                IsChangingPassword = false;
            }
        }

        [RelayCommand]
        private async Task LogoutAllDevicesAsync()
        {
            var confirmed = await _dialog.ShowConfirmationAsync(
                LocalizationService.Instance.GetString("Security_LogoutAllConfirmation"),
                LocalizationService.Instance.GetString("Common_ConfirmationTitle"));

            if (!confirmed)
            {
                return;
            }

            try
            {
                var result = await _authClient.RevokeAllSessionsAsync();
                if (!result.IsSuccess)
                {
                    _dialog.ShowError(result.ErrorMessage ?? LocalizationService.Instance.GetString("Security_SessionRevokeError"), LocalizationService.Instance.GetString("Security_Title"));
                    return;
                }

                Sessions = [];
                ActiveSessions = 0;
                IsSessionCountAvailable = true;
                await _authService.LogoutAsync();
                _dialog.ShowLoginWindow();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to logout all devices");
                _dialog.ShowError(LocalizationService.Instance.GetString("Security_LogoutAllError"), LocalizationService.Instance.GetString("Security_Title"));
            }
        }

        [RelayCommand]
        private async Task LogoutDeviceAsync(int sessionId)
        {
            try
            {
                var result = await _authClient.RevokeSessionAsync(sessionId);
                if (!result.IsSuccess)
                {
                    _dialog.ShowError(result.ErrorMessage ?? LocalizationService.Instance.GetString("Security_SessionRevokeError"), LocalizationService.Instance.GetString("Security_Title"));
                    return;
                }

                Sessions = [.. Sessions.Where(session => session.SessionId != sessionId)];
                ActiveSessions = Sessions.Count;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to logout device");
                _dialog.ShowError(LocalizationService.Instance.GetString("Security_SessionRevokeError"), LocalizationService.Instance.GetString("Security_Title"));
            }
        }

        private static JsonElement? FindSessionArray(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Array)
            {
                return element;
            }

            if (element.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            foreach (var name in new[] { "sessions", "activeSessions", "items", "data", "devices", "results" })
            {
                var value = ReadProperty(element, name);
                if (value is not null)
                {
                    var array = FindSessionArray(value.Value);
                    if (array is not null)
                    {
                        return array;
                    }
                }
            }

            return null;
        }

        private static string DescribeSessionShape(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Array)
            {
                var itemShape = element.GetArrayLength() > 0 && element[0].ValueKind == JsonValueKind.Object
                    ? string.Join(",", element[0].EnumerateObject().Select(property => property.Name))
                    : "no object fields";
                return $"array[{element.GetArrayLength()}]; first item: {itemShape}";
            }

            if (element.ValueKind == JsonValueKind.Object)
            {
                return $"object keys: {string.Join(",", element.EnumerateObject().Select(property => property.Name))}";
            }

            return element.ValueKind.ToString();
        }

        private static bool IsInvalidResetCodeError(string? error)
        {
            if (string.IsNullOrWhiteSpace(error))
            {
                return false;
            }

            var value = error.ToLowerInvariant();
            var mentionsCode = value.Contains("code", StringComparison.Ordinal)
                || value.Contains("код", StringComparison.Ordinal)
                || value.Contains("token", StringComparison.Ordinal);
            var indicatesInvalid = value.Contains("invalid", StringComparison.Ordinal)
                || value.Contains("incorrect", StringComparison.Ordinal)
                || value.Contains("wrong", StringComparison.Ordinal)
                || value.Contains("expired", StringComparison.Ordinal)
                || value.Contains("does not match", StringComparison.Ordinal)
                || value.Contains("not match", StringComparison.Ordinal)
                || value.Contains("невер", StringComparison.Ordinal)
                || value.Contains("не совпад", StringComparison.Ordinal)
                || value.Contains("истек", StringComparison.Ordinal)
                || value.Contains("просроч", StringComparison.Ordinal);
            return mentionsCode && indicatesInvalid;
        }

        private static bool TryReadSessionId(JsonElement item, out int sessionId)
        {
            sessionId = 0;
            var value = ReadProperty(item, "id") ?? ReadProperty(item, "sessionId");
            if (value is null)
            {
                return false;
            }

            if (value.Value.ValueKind == JsonValueKind.Number)
            {
                return value.Value.TryGetInt32(out sessionId);
            }

            return value.Value.ValueKind == JsonValueKind.String
                && int.TryParse(value.Value.GetString(), out sessionId);
        }

        private static string? ReadString(JsonElement item, params string[] names)
        {
            foreach (var name in names)
            {
                var value = ReadProperty(item, name);
                if (value is null)
                {
                    continue;
                }

                if (value.Value.ValueKind == JsonValueKind.String)
                {
                    var text = value.Value.GetString();
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        return text;
                    }
                }
                else if (value.Value.ValueKind == JsonValueKind.Number)
                {
                    return value.Value.GetRawText();
                }
            }

            return null;
        }

        private static bool ReadBoolean(JsonElement item, string name)
        {
            var value = ReadProperty(item, name);
            if (value is null)
            {
                return false;
            }

            if (value.Value.ValueKind == JsonValueKind.True)
            {
                return true;
            }

            return value.Value.ValueKind == JsonValueKind.String
                && bool.TryParse(value.Value.GetString(), out var parsed)
                && parsed;
        }

        private static JsonElement? ReadProperty(JsonElement item, string name)
        {
            foreach (var property in item.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return property.Value;
                }
            }

            return null;
        }

        private string FormatDeviceName(JsonElement item)
        {
            var name = ReadString(item, "deviceName", "device");
            if (!string.IsNullOrWhiteSpace(name) && !LooksLikeUserAgent(name)
                && !IPAddress.TryParse(name, out _))
            {
                return name.Trim();
            }

            var deviceInfo = ReadString(item, "deviceInfo", "userAgent") ?? name;
            if (string.IsNullOrWhiteSpace(deviceInfo) || IPAddress.TryParse(deviceInfo, out _))
            {
                return LocalizationService.Instance.GetString("Security_UnknownDevice");
            }

            string? platform = deviceInfo.Contains("Android", StringComparison.OrdinalIgnoreCase) ? "Android"
                : deviceInfo.Contains("iPhone", StringComparison.OrdinalIgnoreCase) ? "iPhone"
                : deviceInfo.Contains("iPad", StringComparison.OrdinalIgnoreCase) ? "iPad"
                : deviceInfo.Contains("Windows", StringComparison.OrdinalIgnoreCase) ? "Windows"
                : deviceInfo.Contains("Mac OS", StringComparison.OrdinalIgnoreCase) ? "Mac"
                : deviceInfo.Contains("Linux", StringComparison.OrdinalIgnoreCase) ? "Linux"
                : null;

            string? browser = deviceInfo.Contains("Edg/", StringComparison.OrdinalIgnoreCase)
                || deviceInfo.Contains("Edge/", StringComparison.OrdinalIgnoreCase) ? "Microsoft Edge"
                : deviceInfo.Contains("OPR/", StringComparison.OrdinalIgnoreCase) ? "Opera"
                : deviceInfo.Contains("Firefox/", StringComparison.OrdinalIgnoreCase) ? "Firefox"
                : deviceInfo.Contains("Chrome/", StringComparison.OrdinalIgnoreCase) ? "Chrome"
                : deviceInfo.Contains("Safari/", StringComparison.OrdinalIgnoreCase) ? "Safari"
                : null;

            if (platform is not null || browser is not null)
            {
                return string.Join(" · ", new[] { platform, browser }.Where(value => value is not null));
            }

            return LooksLikeUserAgent(deviceInfo) || deviceInfo.Length > 48
                ? LocalizationService.Instance.GetString("Security_UnrecognizedDevice")
                : deviceInfo.Trim();
        }

        private static string GetReadableLocation(JsonElement item)
        {
            var location = ReadString(item, "location");
            return location is not null && !IPAddress.TryParse(location, out _)
                ? location
                : string.Empty;
        }

        private static bool LooksLikeUserAgent(string value) =>
            value.Contains("Mozilla/", StringComparison.OrdinalIgnoreCase)
            || value.Contains("AppleWebKit/", StringComparison.OrdinalIgnoreCase)
            || value.Contains("Windows NT", StringComparison.OrdinalIgnoreCase)
            || value.Contains("Gecko/", StringComparison.OrdinalIgnoreCase);

        private string FormatLastActive(string? lastActive, string? createdAt)
        {
            if (DateTimeOffset.TryParse(lastActive, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var lastActiveAt))
            {
                return LocalizationService.Instance.Format("Security_LastActiveFormat", lastActiveAt.ToLocalTime());
            }

            if (DateTimeOffset.TryParse(createdAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var createdAtTime))
            {
                return LocalizationService.Instance.Format("Security_LoginAtFormat", createdAtTime.ToLocalTime());
            }

            return LocalizationService.Instance.GetString("Security_ActivityUnknown");
        }
    }

    public class SessionInfo
    {
        public int SessionId { get; set; }
        public string DeviceName { get; set; } = string.Empty;
        public string Location { get; set; } = string.Empty;
        public string LastActive { get; set; } = string.Empty;
        public bool IsCurrent { get; set; }
        public bool HasLocation => !string.IsNullOrWhiteSpace(Location);
    }
}
