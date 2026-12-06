using System;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace BTCPayServer.Filters;

internal static class ControllerActionExtensions
{
    public static bool IsUI(this ControllerActionDescriptor action)
    {
        if (action.ControllerName.StartsWith("UI", StringComparison.OrdinalIgnoreCase))
            return true;
        if (action.ControllerName.StartsWith("Greenfield", StringComparison.OrdinalIgnoreCase))
            return false;
        return typeof(Controller).IsAssignableFrom(action.ControllerTypeInfo);
    }
}
