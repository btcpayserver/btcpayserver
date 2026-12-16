using System;
using System.Linq;
using System.Threading.Tasks;
using BTCPayServer.Abstractions.Constants;
using BTCPayServer.Abstractions.Extensions;
using BTCPayServer.Client;
using BTCPayServer.Client.Models;
using BTCPayServer.Data;
using BTCPayServer.Security.Greenfield;
using BTCPayServer.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using NBitcoin;
using NBitcoin.DataEncoders;

namespace BTCPayServer.Controllers.Greenfield
{
    [ApiController]
    [Authorize(AuthenticationSchemes = AuthenticationSchemes.GreenfieldAPIKeys)]
    [EnableCors(CorsPolicies.All)]
    public class GreenfieldApiKeysController(
        APIKeyRepository apiKeyRepository,
        UserManager<ApplicationUser> userManager,
        PermissionService permissionService) : ControllerBase
    {
        [HttpGet("~/api/v1/api-keys/current")]
        public async Task<IActionResult> GetKey()
        {
            if (!ControllerContext.HttpContext.GetAPIKey(out var apiKey))
            {
                return
                    this.CreateAPIError(404, "api-key-not-found", "The api key was not present.");
            }
            var data = await apiKeyRepository.GetKey(new APIKeyRepository.Selector.ByApiKey(apiKey));
            data.Key = apiKey;
            return Ok(FromModel(data));
        }

        [HttpPost("~/api/v1/api-keys")]
        [Authorize(Policy = Policies.UnrestrictedUnscoped, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        public Task<IActionResult> CreateAPIKey(CreateApiKeyRequest request)
        => CreateUserAPIKey(User.GetId(), request);

        [LegacyRoute("POST", "~/api/v1/users/{idOrEmail}/api-keys")]
        [HttpPost("~/api/v1/api-keys/users/{idOrEmail}")]
        [Authorize(Policy = Policies.CanModifyServerSettings, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        public async Task<IActionResult> CreateUserAPIKey(string idOrEmail, CreateApiKeyRequest request)
        {
            request ??= new CreateApiKeyRequest();
            request.Permissions ??= System.Array.Empty<Permission>();

            if (!APIKeyPathPolicy.TryParse(request.PathPolicy, out _, out var policyError))
            {
                request.AddModelError(r => r.PathPolicy, policyError, this);
                return this.CreateValidationError(ModelState);
            }

            if (request.ExpiresAt is { } expiresAt && expiresAt <= DateTimeOffset.UtcNow)
            {
                request.AddModelError(r => r.ExpiresAt, "Expiration must be in the future.", this);
                return this.CreateValidationError(ModelState);
            }

            if (request.Permissions.Length > 100)
            {
                request.AddModelError(r => r.Permissions, "At most 100 permissions are allowed.", this);
                return this.CreateValidationError(ModelState);
            }

            var grantedPermissions = Permission.ToPermissions(User.Claims
                .Where(c => c.Type == GreenfieldConstants.ClaimTypes.Permission)
                .Select(c => c.Value)
                .ToArray()).Select(permission => permission.ToString()).ToHashSet();
            var requestedPermissions = request.Permissions.Distinct().ToArray();
            var deniedPermission = requestedPermissions.FirstOrDefault(requested =>
                !IsPermissionGranted(requested));
            if (deniedPermission is not null)
                return this.CreateAPIPermissionError(deniedPermission.ToString());

            bool IsPermissionGranted(Permission requested)
            {
                if (!permissionService.PermissionNodesByPolicy.TryGetValue(requested.Policy, out var node))
                    return false;

                return node.EnumerateParents().Any(parent =>
                    grantedPermissions.Contains(parent.Definition.Policy) ||
                    requested.Scope is not null &&
                    grantedPermissions.Contains($"{parent.Definition.Policy}:{requested.Scope}"));
            }

            var userId = (await userManager.FindByIdOrEmail(idOrEmail))?.Id;
            if (userId is null)
                return this.UserNotFound();

            var key = APIKeyRepository.New();
            key.UserId = userId;
            key.Label = request.Label;
            key.ExpiresAt = request.ExpiresAt?.ToUniversalTime();
            key.SetBlob(new APIKeyBlob()
            {
                Permissions = requestedPermissions.Select(p => p.ToString()).ToArray(),
                PathPolicy = string.IsNullOrWhiteSpace(request.PathPolicy) ? null : request.PathPolicy
            });
            await apiKeyRepository.CreateKey(key);
            return Ok(FromModel(key));
        }

        [HttpDelete("~/api/v1/api-keys/current")]
        [Authorize(AuthenticationSchemes = AuthenticationSchemes.GreenfieldAPIKeys)]
        public Task<IActionResult> RevokeCurrentKey()
        {
            if (!ControllerContext.HttpContext.GetAPIKey(out var apiKey))
            {
                // Should be impossible (we force apikey auth)
                return Task.FromResult<IActionResult>(BadRequest());
            }
            return RevokeAPIKey(new APIKeyRepository.Selector.ByApiKey(apiKey).GetId());
        }
        [HttpDelete("~/api/v1/api-keys/{apiKeyId}", Order = 1)]
        [Authorize(Policy = Policies.Unrestricted, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        public Task<IActionResult> RevokeAPIKey(string apiKeyId)
        => RevokeAPIKey(User.GetId(), apiKeyId);

        [LegacyRoute("DELETE", "~/api/v1/users/{idOrEmail}/api-keys/{apiKeyId}", Order = 1)]
        [HttpDelete("~/api/v1/api-keys/users/{idOrEmail}/{apiKeyId}")]
        [Authorize(Policy = Policies.CanManageUsers, AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
        public async Task<IActionResult> RevokeAPIKey(string idOrEmail, string apiKeyId)
        {
            var userId = (await userManager.FindByIdOrEmail(idOrEmail))?.Id;
            if (userId is null)
                return this.UserNotFound();
            if (!string.IsNullOrEmpty(apiKeyId) &&
                await apiKeyRepository.Remove(new APIKeyRepository.Selector.ById(apiKeyId), userId))
                return Ok();
            else
                return this.CreateAPIError("apikey-not-found", "This apikey does not exists");
        }


        private static ApiKeyData FromModel(APIKeyData data)
        => new ApiKeyData()
        {
            Id = data.Id,
            Permissions = Permission.ToPermissions(data.GetBlob().Permissions).ToArray(),
            ApiKey = data.Key,
            Label = data.Label ?? string.Empty,
            Created = data.CreatedAt,
            ExpiresAt = data.ExpiresAt,
            PathPolicy = data.GetBlob().PathPolicy
        };
    }
}
