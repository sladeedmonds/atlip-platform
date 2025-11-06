using Microsoft.Graph.Models;

namespace ATLIP.Services;

public interface IGraphService
{
    /// <summary>
    /// Search for users by display name or email
    /// </summary>
    Task<IList<User>> SearchUsersAsync(string searchQuery);

    /// <summary>
    /// Get detailed user profile by ID
    /// </summary>
    Task<User?> GetUserProfileAsync(string userId);

    /// <summary>
    /// Get user's authentication methods
    /// </summary>
    Task<IList<AuthenticationMethod>> GetUserAuthenticationMethodsAsync(string userId);

    /// <summary>
    /// Get the current authenticated user
    /// </summary>
    Task<User?> GetMeAsync();
}