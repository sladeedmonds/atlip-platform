using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using ATLIP.Services;
using ATLIP.Models;

namespace ATLIP.Pages;

public class IndexModel : PageModel
{
    private readonly ILogger<IndexModel> _logger;
    private readonly IGraphService _graphService;
    private readonly IMfaService _mfaService;

    public IndexModel(ILogger<IndexModel> logger, IGraphService graphService, IMfaService mfaService)
    {
        _logger = logger;
        _graphService = graphService;
        _mfaService = mfaService;
    }

    [BindProperty]
    public UserSearchViewModel ViewModel { get; set; } = new();

    public void OnGet()
    {
        // Initialize the page
        ViewModel = new UserSearchViewModel();
        
        // Check for MFA result from TempData (POST-REDIRECT-GET pattern)
        if (TempData.ContainsKey("MfaResult"))
        {
            ViewModel.MfaResult = TempData["MfaResult"]?.ToString();
            ViewModel.ShowMfaResult = TempData["ShowMfaResult"] as bool? ?? false;
            
            // Restore selected user info from TempData if available
            var selectedUserId = TempData["SelectedUserId"]?.ToString();
            var selectedUserPrincipalName = TempData["SelectedUserPrincipalName"]?.ToString();
            
            if (!string.IsNullOrEmpty(selectedUserId) && !string.IsNullOrEmpty(selectedUserPrincipalName))
            {
                // Try to restore from session
                var userJson = HttpContext.Session.GetString($"selected_user_{selectedUserId}");
                if (!string.IsNullOrEmpty(userJson))
                {
                    try
                    {
                        ViewModel.SelectedUser = System.Text.Json.JsonSerializer.Deserialize<UserProfileResult>(userJson);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Failed to restore selected user from session");
                    }
                }
            }
        }
        
        // Load recent verifications from session
        LoadRecentVerifications();
    }

    public async Task<IActionResult> OnPostSearchAsync()
    {
        if (string.IsNullOrWhiteSpace(ViewModel.SearchQuery))
        {
            ModelState.AddModelError(string.Empty, "Please enter a search term.");
            LoadRecentVerifications();
            return Page();
        }

        try
        {
            _logger.LogInformation("Searching for users with query: {SearchQuery}", ViewModel.SearchQuery);

            var users = await _graphService.SearchUsersAsync(ViewModel.SearchQuery);
            ViewModel.SearchResults = users.Select(UserSearchResult.FromGraphUser).ToList();

            _logger.LogInformation("Found {Count} users", ViewModel.SearchResults.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error searching for users");
            ModelState.AddModelError(string.Empty, "An error occurred while searching for users. Please try again.");
        }
        
        LoadRecentVerifications();
        return Page();
    }

    public async Task<IActionResult> OnPostSelectUserAsync(string userId)
    {
        if (string.IsNullOrEmpty(userId))
        {
            ModelState.AddModelError(string.Empty, "Invalid user selection.");
            return Page();
        }

        try
        {
            _logger.LogInformation("Getting profile for user: {UserId}", userId);

            var user = await _graphService.GetUserProfileAsync(userId);
            if (user == null)
            {
                ModelState.AddModelError(string.Empty, "User not found.");
                return Page();
            }

            ViewModel.SelectedUser = UserProfileResult.FromGraphUser(user);

            // Get authentication methods
            try
            {
                var authMethods = await _graphService.GetUserAuthenticationMethodsAsync(userId);
                ViewModel.SelectedUser.AuthenticationMethods = authMethods
                    .Select(AuthMethodInfo.FromGraphAuthMethod)
                    .ToList();

                // Store authentication methods in session for later use
                var authMethodsJson = System.Text.Json.JsonSerializer.Serialize(ViewModel.SelectedUser.AuthenticationMethods);
                HttpContext.Session.SetString($"auth_methods_{userId}", authMethodsJson);

                // Load verification status from session
                foreach (var method in ViewModel.SelectedUser.AuthenticationMethods)
                {
                    var sessionKey = $"mfa_verification_{method.Id}";
                    var verificationJson = HttpContext.Session.GetString(sessionKey);
                    if (!string.IsNullOrEmpty(verificationJson))
                    {
                        try
                        {
                            var verification = System.Text.Json.JsonSerializer.Deserialize<MfaVerificationResult>(verificationJson);
                            if (verification != null)
                            {
                                method.HasBeenVerified = verification.WasApproved;
                                method.LastVerificationTime = verification.Timestamp;
                                method.VerificationStatus = verification.Result switch
                                {
                                    "Success" => verification.WasApproved ? "Approved" : "Denied",
                                    "ChallengeSent" => "Push Sent - Awaiting Response",
                                    _ => verification.Result
                                };
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex, "Failed to deserialize MFA verification result for method {MethodId}", method.Id);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not retrieve authentication methods for user: {UserId}", userId);
                // Continue without auth methods - this is not critical for MFA push
            }

            _logger.LogInformation("Successfully loaded profile for user: {DisplayName}", user.DisplayName);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting user profile");
            ModelState.AddModelError(string.Empty, "An error occurred while getting user profile. Please try again.");
        }
        
        LoadRecentVerifications();
        return Page();
    }

    public async Task<IActionResult> OnPostSendMfaAsync(string userPrincipalName)
    {
        if (string.IsNullOrEmpty(userPrincipalName))
        {
            ModelState.AddModelError(string.Empty, "Invalid user for MFA push.");
            return Page();
        }

        try
        {
            _logger.LogInformation("Sending MFA push to user: {UserPrincipalName}", userPrincipalName);

            ViewModel.IsMfaInProgress = true;
            ViewModel.ShowMfaResult = false;

            // Try to find Microsoft Authenticator method from session storage
            string? methodId = null;
            string? authMethodType = null;
            
            if (ViewModel.SelectedUser != null)
            {
                var sessionKey = $"auth_methods_{ViewModel.SelectedUser.Id}";
                var authMethodsJson = HttpContext.Session.GetString(sessionKey);
                if (!string.IsNullOrEmpty(authMethodsJson))
                {
                    try
                    {
                        var authMethods = System.Text.Json.JsonSerializer.Deserialize<List<AuthMethodInfo>>(authMethodsJson);
                        var authenticatorMethod = authMethods?.FirstOrDefault(m => 
                            m.ODataType == "#microsoft.graph.microsoftAuthenticatorAuthenticationMethod");
                        
                        if (authenticatorMethod != null)
                        {
                            methodId = authenticatorMethod.Id;
                            authMethodType = authenticatorMethod.ODataType;
                            _logger.LogInformation("Auto-selected Microsoft Authenticator method: {MethodId}", methodId);
                        }
                        else
                        {
                            _logger.LogWarning("No Microsoft Authenticator method found, trying phone method");
                            var phoneMethod = authMethods?.FirstOrDefault(m => 
                                m.ODataType == "#microsoft.graph.phoneAuthenticationMethod");
                            if (phoneMethod != null)
                            {
                                methodId = phoneMethod.Id;
                                authMethodType = phoneMethod.ODataType;
                                _logger.LogInformation("Auto-selected phone method: {MethodId}", methodId);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Failed to deserialize authentication methods from session");
                    }
                }
            }

            if (string.IsNullOrEmpty(methodId))
            {
                ViewModel.MfaResult = "❌ No suitable authentication method found. Please try using the specific 'Test MFA' buttons next to individual authentication methods.";
                ViewModel.IsMfaInProgress = false;
                ViewModel.ShowMfaResult = true;
                return Page();
            }

            // Get client IP for MFA request
            var clientIP = HttpContext.Connection.RemoteIpAddress?.ToString();

            var mfaResponse = await _mfaService.SendMfaPushAsync(userPrincipalName, methodId, authMethodType);

            ViewModel.IsMfaInProgress = false;
            ViewModel.ShowMfaResult = true;

            if (mfaResponse.Result == "ChallengeSent")
            {
                ViewModel.MfaResult = $"📱 MFA Push Sent! Check your Microsoft Authenticator app for the verification request from {userPrincipalName}.";
            }
            else if (mfaResponse.IsApproved)
            {
                ViewModel.MfaResult = $"✅ MFA Push Approved! User {userPrincipalName} successfully authenticated.";
            }
            else if (mfaResponse.IsDenied)
            {
                ViewModel.MfaResult = $"❌ MFA Push Denied. User {userPrincipalName} rejected the authentication request.";
            }
            else if (mfaResponse.IsTimeout)
            {
                ViewModel.MfaResult = $"⏰ MFA Push Timeout. User {userPrincipalName} did not respond to the authentication request.";
            }
            else
            {
                ViewModel.MfaResult = $"⚠️ MFA Push Failed: {mfaResponse.Message}";
            }

            _logger.LogInformation("MFA result for {UserPrincipalName}: {Result}", 
                userPrincipalName, mfaResponse.Result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending MFA push");
            ViewModel.IsMfaInProgress = false;
            ViewModel.ShowMfaResult = true;
            ViewModel.MfaResult = "❌ An error occurred while sending the MFA push. Please check the configuration and try again.";
        }

        return Page();
    }

    public async Task<IActionResult> OnPostSendMfaToMethodAsync(string userPrincipalName, string methodId, string userId)
    {
        if (string.IsNullOrEmpty(userPrincipalName) || string.IsNullOrEmpty(methodId) || string.IsNullOrEmpty(userId))
        {
            ModelState.AddModelError(string.Empty, "Invalid user or authentication method for MFA push.");
            return Page();
        }

        try
        {
            _logger.LogInformation("Sending MFA push to user: {UserPrincipalName} using method: {MethodId}", 
                userPrincipalName, methodId);

            ViewModel.IsMfaInProgress = true;
            ViewModel.ShowMfaResult = false;

            // Find the authentication method type from the current user's methods
            string? authMethodType = null;
            
            // First try to get from ViewModel if available
            if (ViewModel.SelectedUser?.AuthenticationMethods != null)
            {
                var authMethod = ViewModel.SelectedUser.AuthenticationMethods
                    .FirstOrDefault(m => m.Id == methodId);
                authMethodType = authMethod?.ODataType;
                
                _logger.LogInformation("Found authentication method type from ViewModel: {AuthMethodType} for method ID: {MethodId}", 
                    authMethodType, methodId);
            }
            
            // If not found in ViewModel, try to get from session storage
            if (authMethodType == null)
            {
                _logger.LogInformation("Authentication methods not found in ViewModel, trying session storage for user: {UserId}", userId);
                
                var sessionKey = $"auth_methods_{userId}";
                var authMethodsJson = HttpContext.Session.GetString(sessionKey);
                if (!string.IsNullOrEmpty(authMethodsJson))
                {
                    try
                    {
                        var authMethods = System.Text.Json.JsonSerializer.Deserialize<List<AuthMethodInfo>>(authMethodsJson);
                        var authMethod = authMethods?.FirstOrDefault(m => m.Id == methodId);
                        if (authMethod != null)
                        {
                            authMethodType = authMethod.ODataType;
                            _logger.LogInformation("Found authentication method type from session: {AuthMethodType} for method ID: {MethodId}", 
                                authMethodType, methodId);
                        }
                        else
                        {
                            _logger.LogWarning("Could not find authentication method with ID: {MethodId} in session storage", methodId);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Failed to deserialize authentication methods from session");
                    }
                }
                else
                {
                    _logger.LogWarning("No authentication methods found in session storage for user: {UserId}", userId);
                }
            }
            
            if (authMethodType == null)
            {
                _logger.LogWarning("Could not find authentication method type for method ID: {MethodId}", methodId);
            }
            else
            {
                _logger.LogInformation("Using authentication method type: {AuthMethodType} for method ID: {MethodId}", 
                    authMethodType, methodId);
            }

            // Get client IP for MFA request
            var clientIP = HttpContext.Connection.RemoteIpAddress?.ToString();

            var mfaResponse = await _mfaService.SendMfaPushAsync(userPrincipalName, methodId, authMethodType);

            ViewModel.IsMfaInProgress = false;
            ViewModel.ShowMfaResult = true;

            // Track verification result
            var verificationResult = new MfaVerificationResult
            {
                UserPrincipalName = userPrincipalName,
                MethodId = methodId,
                Timestamp = DateTime.UtcNow,
                WasApproved = mfaResponse.IsApproved,
                SessionId = mfaResponse.SessionId,
                Result = mfaResponse.Result
            };

            // Store verification in session for tracking
            HttpContext.Session.SetString($"mfa_verification_{methodId}", 
                System.Text.Json.JsonSerializer.Serialize(verificationResult));

            if (mfaResponse.Result == "ChallengeSent")
            {
                ViewModel.MfaResult = $"📱 Identity verification request sent to {userPrincipalName}. Ask the caller to check their authenticator app.";
            }
            else if (mfaResponse.IsApproved)
            {
                ViewModel.MfaResult = $"✅ Identity Verified! Caller {userPrincipalName} approved the verification request. You may proceed with the call.";
            }
            else if (mfaResponse.IsDenied)
            {
                ViewModel.MfaResult = $"❌ Identity Verification Denied. Caller {userPrincipalName} rejected the verification request. Do NOT proceed with sensitive information.";
            }
            else if (mfaResponse.IsTimeout)
            {
                ViewModel.MfaResult = $"⏰ Identity Verification Timeout. Caller {userPrincipalName} did not respond to the request. Consider asking them to check their device or try again.";
            }
            else
            {
                ViewModel.MfaResult = $"⚠️ Identity Verification Failed: {mfaResponse.Message}";
            }

            _logger.LogInformation("MFA result for {UserPrincipalName} method {MethodId}: {Result}", 
                userPrincipalName, methodId, mfaResponse.Result);
            
            // Add to verification history
            AddToVerificationHistory(new MfaVerificationHistory
            {
                Timestamp = DateTime.UtcNow,
                UserPrincipalName = userPrincipalName,
                UserDisplayName = ViewModel.SelectedUser?.DisplayName ?? userPrincipalName,
                AuthenticationMethodType = authMethodType ?? "Unknown",
                Result = mfaResponse.Result,
                WasApproved = mfaResponse.IsApproved,
                SessionId = mfaResponse.SessionId
            });
            
            // Store MFA result and user info in TempData for PRG pattern
            TempData["MfaResult"] = ViewModel.MfaResult;
            TempData["ShowMfaResult"] = true;
            TempData["SelectedUserId"] = userId;
            TempData["SelectedUserPrincipalName"] = userPrincipalName;
            
            // Redirect to GET to prevent re-submission on refresh (POST-REDIRECT-GET pattern)
            return RedirectToPage();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending MFA push to method");
            
            // Store error in TempData
            TempData["MfaResult"] = "❌ An error occurred while sending the MFA push. Please check the configuration and try again.";
            TempData["ShowMfaResult"] = true;
            TempData["SelectedUserId"] = userId;
            TempData["SelectedUserPrincipalName"] = userPrincipalName;
            
            // Redirect to GET to prevent re-submission on refresh
            return RedirectToPage();
        }
    }
    
    private void LoadRecentVerifications()
    {
        var verificationsJson = HttpContext.Session.GetString("mfa_verification_history");
        if (!string.IsNullOrEmpty(verificationsJson))
        {
            try
            {
                var verifications = System.Text.Json.JsonSerializer.Deserialize<List<MfaVerificationHistory>>(verificationsJson);
                ViewModel.RecentVerifications = verifications ?? new List<MfaVerificationHistory>();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to load verification history from session");
                ViewModel.RecentVerifications = new List<MfaVerificationHistory>();
            }
        }
    }
    
    private void AddToVerificationHistory(MfaVerificationHistory verification)
    {
        LoadRecentVerifications();
        
        // Add new verification to the beginning of the list
        ViewModel.RecentVerifications.Insert(0, verification);
        
        // Keep only the last 20 verifications
        if (ViewModel.RecentVerifications.Count > 20)
        {
            ViewModel.RecentVerifications = ViewModel.RecentVerifications.Take(20).ToList();
        }
        
        // Save to session
        try
        {
            var verificationsJson = System.Text.Json.JsonSerializer.Serialize(ViewModel.RecentVerifications);
            HttpContext.Session.SetString("mfa_verification_history", verificationsJson);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to save verification history to session");
        }
    }
}

// MFA Verification Result for tracking
public class MfaVerificationResult
{
    public string UserPrincipalName { get; set; } = string.Empty;
    public string MethodId { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
    public bool WasApproved { get; set; }
    public string SessionId { get; set; } = string.Empty;
    public string Result { get; set; } = string.Empty;
}
