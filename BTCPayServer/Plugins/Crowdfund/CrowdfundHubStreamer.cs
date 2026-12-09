using System.Threading;
using System.Threading.Tasks;
using BTCPayServer.Controllers;
using BTCPayServer.Events;
using BTCPayServer.HostedServices;
using BTCPayServer.Logging;
using BTCPayServer.Services;
using BTCPayServer.Services.Apps;
using Microsoft.AspNetCore.SignalR;

namespace BTCPayServer.Plugins.Crowdfund
{
    public class CrowdfundHubStreamer : EventHostedServiceBase
    {
        private readonly AppService _appService;
        private readonly PrettyNameProvider _prettyNameProvider;
        private readonly IHubContext<CrowdfundHub> _HubContext;

        public CrowdfundHubStreamer(EventAggregator eventAggregator,
           IHubContext<CrowdfundHub> hubContext,
           AppService appService,
           PrettyNameProvider prettyNameProvider,
           Logs logs) : base(eventAggregator, logs)
        {
            _appService = appService;
            _prettyNameProvider = prettyNameProvider;
            _HubContext = hubContext;
        }

        protected override void SubscribeToEvents()
        {
            Subscribe<InvoiceEvent>();
            Subscribe<UIAppsController.AppUpdated>();
        }

        protected override async Task ProcessEvent(object evt, CancellationToken cancellationToken)
        {
            if (evt is InvoiceEvent invoiceEvent)
            {
                foreach (var appId in AppService.GetAppInternalTags(invoiceEvent.Invoice))
                {
                    if (!await IsPublicCrowdfund(appId))
                        continue;

                    if (invoiceEvent.Name == InvoiceEvent.ReceivedPayment)
                    {
                        await _HubContext.Clients.Group(appId).SendCoreAsync(CrowdfundHub.PaymentReceived, new object[]
                            {
                        invoiceEvent.Payment.Value,
                        invoiceEvent.Payment.Currency,
                        _prettyNameProvider.PrettyName(invoiceEvent.Payment.PaymentMethodId),
                        invoiceEvent.Payment.PaymentMethodId.ToString()
                            }, cancellationToken);
                    }
                    await InfoUpdated(appId);
                }
            }
            else if (evt is UIAppsController.AppUpdated app && await IsPublicCrowdfund(app.AppId))
            {
                await InfoUpdated(app.AppId);
            }
        }

        private async Task InfoUpdated(string appId)
        {
            var info = await _appService.GetInfo(appId);
            await _HubContext.Clients.Group(appId).SendCoreAsync(CrowdfundHub.InfoUpdated, new object[] { info });
        }

        private async Task<bool> IsPublicCrowdfund(string appId)
        {
            var app = await _appService.GetApp(appId, CrowdfundAppType.AppType);
            return app?.GetSettings<CrowdfundSettings>().Enabled is true;
        }
    }
}
