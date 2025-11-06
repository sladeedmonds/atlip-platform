namespace ATLIP.Services;

public interface IMfaService
{
    /// <summary>
    /// Send MFA push notification to a user
    /// </summary>
    /// <param name="userPrincipalName">The UPN of the user to send MFA push to</param>
    /// <param name="authenticationMethodId">The ID of the specific authentication method to use</param>
    /// <param name="authenticationMethodType">The type of authentication method (e.g., #microsoft.graph.microsoftAuthenticatorAuthenticationMethod)</param>
    /// <returns>MFA response indicating success, denial, or timeout</returns>
    Task<MfaResponse> SendMfaPushAsync(string userPrincipalName, string? authenticationMethodId = null, string? authenticationMethodType = null);
}

public class MfaResponse
{
    public bool IsSuccess { get; set; }
    public string Result { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public bool AuthenticationResult { get; set; }
    public string SessionId { get; set; } = string.Empty;
    
    public bool IsApproved => IsSuccess && AuthenticationResult && Result == "Success";
    public bool IsDenied => Result == "PhoneAppDenied";
    public bool IsTimeout => Result == "PhoneAppNoResponse";
}