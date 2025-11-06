using Microsoft.Graph.Models;
using Microsoft.Identity.Web;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ATLIP.Services;

// Custom authentication method model to properly deserialize @odata.type
public class CustomAuthMethod
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }
    
    [JsonPropertyName("@odata.type")]
    public string? OdataType { get; set; }
    
    [JsonExtensionData]
    public Dictionary<string, object>? AdditionalData { get; set; }
}

public class GraphService : IGraphService
{
    private readonly HttpClient _httpClient;
    private readonly ITokenAcquisition _tokenAcquisition;
    private readonly ILogger<GraphService> _logger;
    private readonly string[] _scopes = new[] { "User.Read", "User.ReadBasic.All" };

    public GraphService(HttpClient httpClient, ITokenAcquisition tokenAcquisition, ILogger<GraphService> logger)
    {
        _httpClient = httpClient;
        _tokenAcquisition = tokenAcquisition;
        _logger = logger;
        _httpClient.BaseAddress = new Uri("https://graph.microsoft.com/v1.0/");
    }

    private async Task<HttpClient> GetAuthenticatedClientAsync()
    {
        var accessToken = await _tokenAcquisition.GetAccessTokenForUserAsync(_scopes);
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return _httpClient;
    }

    public async Task<IList<User>> SearchUsersAsync(string searchQuery)
    {
        try
        {
            _logger.LogInformation("Searching for users with query: {SearchQuery}", searchQuery);

            var client = await GetAuthenticatedClientAsync();
            var filter = $"startswith(displayName,'{searchQuery}') or startswith(mail,'{searchQuery}') or startswith(userPrincipalName,'{searchQuery}')";
            var select = "id,displayName,mail,userPrincipalName,jobTitle,department";
            
            var response = await client.GetAsync($"users?$filter={Uri.EscapeDataString(filter)}&$select={select}&$top=20");
            
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("Graph API request failed: {StatusCode} - {ReasonPhrase}", response.StatusCode, response.ReasonPhrase);
                return new List<User>();
            }

            var content = await response.Content.ReadAsStringAsync();
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var result = JsonSerializer.Deserialize<GraphResponse<User>>(content, options);

            return result?.Value ?? new List<User>();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error searching for users with query: {SearchQuery}", searchQuery);
            throw;
        }
    }

    public async Task<User?> GetUserProfileAsync(string userId)
    {
        try
        {
            _logger.LogInformation("Getting user profile for ID: {UserId}", userId);

            var client = await GetAuthenticatedClientAsync();
            var select = "id,displayName,mail,userPrincipalName,jobTitle,department,officeLocation,mobilePhone,businessPhones,accountEnabled,createdDateTime";
            
            var response = await client.GetAsync($"users/{userId}?$select={select}");
            
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("Graph API request failed: {StatusCode} - {ReasonPhrase}", response.StatusCode, response.ReasonPhrase);
                return null;
            }

            var content = await response.Content.ReadAsStringAsync();
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var user = JsonSerializer.Deserialize<User>(content, options);

            return user;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting user profile for ID: {UserId}", userId);
            return null;
        }
    }

    public async Task<IList<AuthenticationMethod>> GetUserAuthenticationMethodsAsync(string userId)
    {
        try
        {
            _logger.LogInformation("Getting authentication methods for user: {UserId}", userId);

            var client = await GetAuthenticatedClientAsync();
            
            var response = await client.GetAsync($"users/{userId}/authentication/methods");
            
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("Graph API request failed: {StatusCode} - {ReasonPhrase}", response.StatusCode, response.ReasonPhrase);
                return new List<AuthenticationMethod>();
            }

            var content = await response.Content.ReadAsStringAsync();
            _logger.LogInformation("Authentication methods response: {Content}", content);
            
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var result = JsonSerializer.Deserialize<GraphResponse<CustomAuthMethod>>(content, options);

            if (result?.Value != null)
            {
                foreach (var method in result.Value)
                {
                    _logger.LogInformation("Found auth method - ID: {Id}, Type: {Type}", method.Id, method.OdataType);
                }
            }

            // Convert to Microsoft Graph SDK model
            var authMethods = result?.Value?.Select(m => new AuthenticationMethod
            {
                Id = m.Id,
                OdataType = m.OdataType,
                AdditionalData = m.AdditionalData
            }).ToList() ?? new List<AuthenticationMethod>();

            return authMethods;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting authentication methods for user: {UserId}", userId);
            return new List<AuthenticationMethod>();
        }
    }

    public async Task<User?> GetMeAsync()
    {
        try
        {
            _logger.LogInformation("Getting current user profile");

            var client = await GetAuthenticatedClientAsync();
            var select = "id,displayName,mail,userPrincipalName,jobTitle,department";
            
            var response = await client.GetAsync($"me?$select={select}");
            
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("Graph API request failed: {StatusCode} - {ReasonPhrase}", response.StatusCode, response.ReasonPhrase);
                return null;
            }

            var content = await response.Content.ReadAsStringAsync();
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var user = JsonSerializer.Deserialize<User>(content, options);

            return user;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting current user profile");
            return null;
        }
    }
}

public class GraphResponse<T>
{
    public List<T>? Value { get; set; }
}