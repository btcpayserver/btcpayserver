using System;
using BTCPayServer.Plugins.Translations;
using Microsoft.AspNetCore.Mvc;

namespace BTCPayServer.Filters;

/// <summary>
/// Selects the storefront language when the action or controller's route
/// identifies a store. This does not affect availability when UI is disabled.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class StorefrontAttribute() : TypeFilterAttribute(typeof(StoreLanguageFilter));
