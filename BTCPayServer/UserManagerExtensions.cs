#nullable enable
using System;
using System.Threading.Tasks;
using BTCPayServer.Data;
using BTCPayServer.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;

namespace BTCPayServer
{
    public static class UserManagerExtensions
    {
        private const string InvitationPurpose = "invitation";

        public static async Task<TUser?> FindByIdOrEmail<TUser>(this UserManager<TUser> userManager, string? idOrEmail) where TUser : class
        {
            if (string.IsNullOrEmpty(idOrEmail))
                return null;
            if (idOrEmail.Contains('@'))
                return await userManager.FindByEmailAsync(idOrEmail);

            return await userManager.FindByIdAsync(idOrEmail);
        }

        public static async Task<bool> IsAuthenticatorConfigured(this UserManager<ApplicationUser> userManager, ApplicationUser user)
        {
            return (await userManager.GetValidTwoFactorProvidersAsync(user)).Contains(userManager.Options.Tokens.AuthenticatorTokenProvider);
        }

        public static async Task<bool> CheckPasswordWithLockoutAsync(this UserManager<ApplicationUser> userManager, ApplicationUser user, string? password)
        {
            if (string.IsNullOrEmpty(password) || await userManager.IsLockedOutAsync(user))
                return false;
            if (await userManager.CheckPasswordAsync(user, password))
            {
                // Verifying a password for an account change is not a completed 2FA sign-in.
                return true;
            }
            await userManager.AccessFailedAsync(user);
            return false;
        }

        public static async Task<string?> GenerateInvitationTokenAsync(this UserManager<ApplicationUser> userManager, string userId)
        {
            var token = Guid.NewGuid().ToString("n")[..12];
            return await userManager.SetInvitationTokenAsync(userId, token) ? token : null;
        }

        public static async Task TwoFactorSignInAsync(this SignInManager<ApplicationUser> signInManager, ApplicationUser user)
        {
            var userIdAsync = await signInManager.UserManager.GetUserIdAsync(user);
            var storeTwoFactorInfoMethod = typeof(SignInManager<ApplicationUser>).GetMethod("StoreTwoFactorInfo", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            var principal = (System.Security.Claims.ClaimsPrincipal)storeTwoFactorInfoMethod!.Invoke(null, new object[] { userIdAsync, (null as string)! })!;
            await signInManager.Context.SignInAsync(IdentityConstants.TwoFactorUserIdScheme, principal!);
        }

        public static Task<bool> UnsetInvitationTokenAsync(this UserManager<ApplicationUser> userManager, string userId)
        => userManager.SetInvitationTokenAsync(userId, null);

        public static bool HasInvitationToken(this UserManager<ApplicationUser> userManager, ApplicationUser user, string? token = null)
        {
            var blob = user.GetBlob() ?? new UserBlob();
            return token == null ? !string.IsNullOrEmpty(blob.InvitationToken) : blob.InvitationToken == token;
        }

        private static async Task<bool> SetInvitationTokenAsync(this UserManager<ApplicationUser> userManager, string userId, string? token)
        {
            var user = await userManager.FindByIdAsync(userId);
            if (user == null) return false;
            var blob = user.GetBlob() ?? new UserBlob();
            blob.InvitationToken = token;
            user.SetBlob(blob);
            await userManager.UpdateAsync(user);
            return true;
        }

        public static async Task<ApplicationUser?> FindByInvitationTokenAsync(this UserManager<ApplicationUser> userManager, string userId, string token)
        {
            var user = await userManager.FindByIdAsync(userId);
            var isValid = user is not null && (
                user.GetBlob()?.InvitationToken == token ||
                // backwards-compatibility with old tokens
                await userManager.VerifyUserTokenAsync(user, InvitationTokenProviderOptions.ProviderName, InvitationPurpose, token));
            return isValid ? user : null;
        }
    }
}
