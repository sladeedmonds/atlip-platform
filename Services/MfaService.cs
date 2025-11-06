using System.Net.Http.Headers;
using System.Text;
using System.Xml.Linq;

namespace ATLIP.Services;

public class MfaService : IMfaService
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;
    private readonly ILogger<MfaService> _logger;

    public MfaService(HttpClient httpClient, IConfiguration configuration, ILogger<MfaService> logger)
    {
        _httpClient = httpClient;
        _configuration = configuration;
        _logger = logger;
    }

        public async Task<MfaResponse> SendMfaPushAsync(string userPrincipalName, string? authenticationMethodId = null, string? authenticationMethodType = null)
    {
        try
        {
            _logger.LogInformation("Sending MFA push to user: {UserPrincipalName}", userPrincipalName);

            // Get access token for MFA service
            var accessToken = await GetMfaAccessTokenAsync();
            if (string.IsNullOrEmpty(accessToken))
            {
                throw new InvalidOperationException("Failed to acquire MFA access token");
            }

            // Prepare MFA request XML - include AuthenticationMethodId when available to force specific method
            var callerIP = "UNKNOWN:"; // Use exact format from working example
            var mfaRequestXml = CreateMfaRequestXml(userPrincipalName, callerIP, authenticationMethodId);
            
            _logger.LogInformation("MFA Request XML: {RequestXml}", mfaRequestXml);

            // Send MFA request
                        var mfaEndpoint = "https://strongauthenticationservice.auth.microsoft.com/StrongAuthenticationService.svc/Connector//BeginTwoWayAuthentication";
            var request = new HttpRequestMessage(HttpMethod.Post, mfaEndpoint)
            {
                Content = new StringContent(mfaRequestXml, Encoding.UTF8, "application/xml")
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

            _logger.LogInformation("Sending MFA request to: {Endpoint}", mfaEndpoint);

            var response = await _httpClient.SendAsync(request);
            var responseContent = await response.Content.ReadAsStringAsync();

            _logger.LogInformation("MFA response status: {StatusCode}", response.StatusCode);
            _logger.LogInformation("MFA response content: {Content}", responseContent);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("MFA request failed with status: {StatusCode}, Content: {Content}", 
                    response.StatusCode, responseContent);
                return new MfaResponse
                {
                    IsSuccess = false,
                    Result = "RequestFailed",
                    Message = $"HTTP {response.StatusCode}: {responseContent}"
                };
            }

            // Parse XML response
            return ParseMfaResponse(responseContent);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending MFA push to user: {UserPrincipalName}", userPrincipalName);
            return new MfaResponse
            {
                IsSuccess = false,
                Result = "Exception",
                Message = ex.Message
            };
        }
    }

    private async Task<string?> GetMfaAccessTokenAsync()
    {
        try
        {
            var clientId = _configuration["MfaClient:ClientId"]!;
            var clientSecret = _configuration["MfaClient:ClientSecret"]!;
            var tenantId = _configuration["MfaClient:TenantId"]!;
            var resource = _configuration["MfaClient:Resource"]!;

            var tokenEndpoint = $"https://login.microsoftonline.com/{tenantId}/oauth2/token";

            var tokenRequest = new Dictionary<string, string>
            {
                ["resource"] = "https://adnotifications.windowsazure.com/StrongAuthenticationService.svc/Connector",
                ["client_id"] = _configuration["MfaClient:ClientId"] ?? throw new InvalidOperationException("MFA Client ID not configured"),
                ["client_secret"] = _configuration["MfaClient:ClientSecret"] ?? throw new InvalidOperationException("MFA Client Secret not configured"),
                ["grant_type"] = "client_credentials",
                ["scope"] = "openid"
            };

            var request = new HttpRequestMessage(HttpMethod.Post, tokenEndpoint)
            {
                Content = new FormUrlEncodedContent(tokenRequest)
            };

            _logger.LogInformation("Requesting MFA access token from: {TokenEndpoint}", tokenEndpoint);

            var response = await _httpClient.SendAsync(request);
            var responseContent = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("Token request failed: {StatusCode}, Content: {Content}", 
                    response.StatusCode, responseContent);
                return null;
            }

            // Parse token response (simple JSON parsing for access_token)
            var tokenStart = responseContent.IndexOf("\"access_token\":\"") + 16;
            var tokenEnd = responseContent.IndexOf("\"", tokenStart);
            
            if (tokenStart > 15 && tokenEnd > tokenStart)
            {
                var token = responseContent.Substring(tokenStart, tokenEnd - tokenStart);
                _logger.LogInformation("Successfully acquired MFA access token");
                return token;
            }

            _logger.LogError("Failed to parse access token from response");
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting MFA access token");
            return null;
        }
    }

    private string CreateMfaRequestXml(string userPrincipalName, string? callerIP, string? authenticationMethodId = null)
    {
        var contextId = Guid.NewGuid().ToString();
        var clientIP = "UNKNOWN:"; // Use exact format from working example

        // Based on entraneer.com analysis: The key is NOT UsePhoneAppNotification
        // Instead, we need to check if user has Authenticator configured for notifications
        // and then let the API use the default method (which should be app notification if available)
        // Critical: Only use OverrideVoiceOtp and PhoneAppOTP properties
        var xml = $@"<BeginTwoWayAuthenticationRequest>
    <Version>1.0</Version>
    <UserPrincipalName>{userPrincipalName}</UserPrincipalName>
    <Lcid>en-us</Lcid>
    <AuthenticationMethodProperties xmlns:a=""http://schemas.microsoft.com/2003/10/Serialization/Arrays"">
        <a:KeyValueOfstringstring>
            <a:Key>OverrideVoiceOtp</a:Key>
            <a:Value>false</a:Value>
        </a:KeyValueOfstringstring>
        <a:KeyValueOfstringstring>
            <a:Key>PhoneAppOTP</a:Key>
            <a:Value>false</a:Value>
        </a:KeyValueOfstringstring>
    </AuthenticationMethodProperties>
    <ContextId>{contextId}</ContextId>
    <SyncCall>true</SyncCall>
    <RequireUserMatch>true</RequireUserMatch>
    <CallerName>radius</CallerName>
    <CallerIP>{clientIP}</CallerIP>
</BeginTwoWayAuthenticationRequest>";

        return xml;
    }

    private MfaResponse ParseMfaResponse(string xmlResponse)
    {
        try
        {
            var doc = XDocument.Parse(xmlResponse);
            var response = doc.Root;

            if (response?.Name.LocalName != "BeginTwoWayAuthenticationResponse")
            {
                return new MfaResponse
                {
                    IsSuccess = false,
                    Result = "InvalidResponse",
                    Message = "Invalid XML response format"
                };
            }

            var result = response.Element("Result");
            var resultValue = result?.Element("Value")?.Value ?? "Unknown";
            var resultMessage = result?.Element("Message")?.Value ?? "";
            
            // Handle AuthenticationResult - can be "true", "false", "challenge", etc.
            var authResultValue = response.Element("AuthenticationResult")?.Value ?? "false";
            var authResult = authResultValue.Equals("true", StringComparison.OrdinalIgnoreCase);
            
            var sessionId = response.Element("SessionId")?.Value ?? "";

            // If authResultValue is "challenge", it means push was sent and waiting for response
            var isChallengeSent = authResultValue.Equals("challenge", StringComparison.OrdinalIgnoreCase);
            
            var mfaResponse = new MfaResponse
            {
                IsSuccess = true,
                Result = isChallengeSent ? "ChallengeSent" : resultValue,
                Message = isChallengeSent ? "MFA push notification sent successfully. Please check your authenticator app." : resultMessage,
                AuthenticationResult = authResult,
                SessionId = sessionId
            };

            _logger.LogInformation("MFA Response - Result: {Result}, AuthResult: {AuthResult} (raw: {RawAuthResult}), SessionId: {SessionId}",
                resultValue, authResult, authResultValue, sessionId);

            return mfaResponse;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error parsing MFA response XML");
            return new MfaResponse
            {
                IsSuccess = false,
                Result = "ParseError",
                Message = $"Failed to parse XML response: {ex.Message}"
            };
        }
    }
}