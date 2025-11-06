using Microsoft.Graph.Models;

namespace ATLIP.Models;

public class UserSearchViewModel
{
    public string SearchQuery { get; set; } = string.Empty;
    public List<UserSearchResult> SearchResults { get; set; } = new();
    public UserProfileResult? SelectedUser { get; set; }
    public string? MfaResult { get; set; }
    public bool ShowMfaResult { get; set; }
    public bool IsMfaInProgress { get; set; }
    public List<MfaVerificationHistory> RecentVerifications { get; set; } = new();
}

public class UserSearchResult
{
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string UserPrincipalName { get; set; } = string.Empty;
    public string JobTitle { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;

    public static UserSearchResult FromGraphUser(User user)
    {
        return new UserSearchResult
        {
            Id = user.Id ?? string.Empty,
            DisplayName = user.DisplayName ?? string.Empty,
            Email = user.Mail ?? string.Empty,
            UserPrincipalName = user.UserPrincipalName ?? string.Empty,
            JobTitle = user.JobTitle ?? string.Empty,
            Department = user.Department ?? string.Empty
        };
    }
}

public class UserProfileResult
{
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string UserPrincipalName { get; set; } = string.Empty;
    public string JobTitle { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public string OfficeLocation { get; set; } = string.Empty;
    public string MobilePhone { get; set; } = string.Empty;
    public List<string> BusinessPhones { get; set; } = new();
    public bool AccountEnabled { get; set; }
    public DateTime? CreatedDateTime { get; set; }
    public List<AuthMethodInfo> AuthenticationMethods { get; set; } = new();

    public static UserProfileResult FromGraphUser(User user)
    {
        return new UserProfileResult
        {
            Id = user.Id ?? string.Empty,
            DisplayName = user.DisplayName ?? string.Empty,
            Email = user.Mail ?? string.Empty,
            UserPrincipalName = user.UserPrincipalName ?? string.Empty,
            JobTitle = user.JobTitle ?? string.Empty,
            Department = user.Department ?? string.Empty,
            OfficeLocation = user.OfficeLocation ?? string.Empty,
            MobilePhone = user.MobilePhone ?? string.Empty,
            BusinessPhones = user.BusinessPhones?.ToList() ?? new List<string>(),
            AccountEnabled = user.AccountEnabled ?? false,
            CreatedDateTime = user.CreatedDateTime?.DateTime
        };
    }
}

public class AuthMethodInfo
{
    public string Id { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string ODataType { get; set; } = string.Empty; // Store the full OData type
    public string DisplayName { get; set; } = string.Empty;
    public bool HasBeenVerified { get; set; } = false;
    public DateTime? LastVerificationTime { get; set; }
    public string VerificationStatus { get; set; } = "Not Tested";

    public static AuthMethodInfo FromGraphAuthMethod(AuthenticationMethod authMethod)
    {
        var methodType = authMethod.OdataType?.Split('.').LastOrDefault()?.ToLowerInvariant() ?? "unknown";
        var displayName = methodType switch
        {
            "microsoftauthenticatorauthenticationmethod" => "Microsoft Authenticator",
            "phoneauthenticationmethod" => "Phone Authentication", 
            "emailauthenticationmethod" => "Email Authentication",
            "fido2authenticationmethod" => "FIDO2 Security Key",
            "passwordauthenticationmethod" => "Password",
            "softwareoathauthenticationmethod" => "Software OATH Token",
            "temporaryaccesspassauthenticationmethod" => "Temporary Access Pass",
            "windowshelloforbusinessauthenticationmethod" => "Windows Hello for Business",
            _ => $"{methodType.Replace("authenticationmethod", "").ToUpperInvariant()} Authentication"
        };

        return new AuthMethodInfo
        {
            Id = authMethod.Id ?? string.Empty,
            Type = methodType,
            ODataType = authMethod.OdataType ?? string.Empty, // Store the full OData type
            DisplayName = displayName
        };
    }
}
public class MfaVerificationHistory
{
    public DateTime Timestamp { get; set; }
    public string UserPrincipalName { get; set; } = string.Empty;
    public string UserDisplayName { get; set; } = string.Empty;
    public string AuthenticationMethodType { get; set; } = string.Empty;
    public string Result { get; set; } = string.Empty;
    public bool WasApproved { get; set; }
    public string SessionId { get; set; } = string.Empty;
    
    public string ResultIcon => Result switch
    {
        "Success" => WasApproved ? "✅" : "❌",
        "PhoneAppDenied" => "❌",
        "PhoneAppNoResponse" => "⏰",
        "ChallengeSent" => "📱",
        _ => "❓"
    };
    
    public string ResultClass => Result switch
    {
        "Success" => WasApproved ? "text-success" : "text-danger",
        "PhoneAppDenied" => "text-danger",
        "PhoneAppNoResponse" => "text-warning",
        "ChallengeSent" => "text-info",
        _ => "text-muted"
    };
    
    public string ResultText => Result switch
    {
        "Success" => WasApproved ? "Approved" : "Denied",
        "PhoneAppDenied" => "Denied",
        "PhoneAppNoResponse" => "Timeout",
        "ChallengeSent" => "Push Sent",
        _ => Result
    };
}
