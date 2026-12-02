using System;
using System.Collections.Generic;

namespace BTCPayServer.Client;

public partial class BTCPayServerClient
{
    public static Uri GenerateAuthorizeUri(Uri btcpayHost, string[] permissions, bool strict = true,
        bool selectiveStores = false, Uri redirect = null)
    {
        var result = new UriBuilder(btcpayHost) { Path = "api-keys/authorize" };
        AppendPayloadToQuery(result,
            new Dictionary<string, object>
            {
                {"strict", strict}, {"selectiveStores", selectiveStores}, {"permissions", permissions}
            });

        if (redirect != null)
        {
            AppendPayloadToQuery(result, new KeyValuePair<string, object>("redirect", redirect));
        }

        return result.Uri;
    }
}
