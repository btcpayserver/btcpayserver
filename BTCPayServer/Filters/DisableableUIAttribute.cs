using System;

namespace BTCPayServer.Filters;

/// <summary>
/// Disables a UI action or controller when --disableui is enabled,
/// even if it permits anonymous access.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class DisableableUIAttribute : Attribute;
