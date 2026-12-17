# Changelog

## 2.5.1

### Breaking changes

* **Reports**: Require permission to access the underlying data in addition to the permission to view reports. Show which permission is missing for each built-in report (#7940) @TChukwuleta @NicolasDorier
* **Invoice notifications**: Ignore `serverIpn` on Pay Buttons and `notificationURL` on anonymous BitPay API requests. Use a store webhook or authenticate BitPay API requests to receive payment notifications (#7958) @NicolasDorier

### Improvements

* **Sign-in**: Ask users to confirm the account shown after scanning a login QR code. Invalidate unused codes and pending confirmations when the password changes (#7952) @NicolasDorier
* **Invoices**: Show only the 30 most recent webhook deliveries on the invoice details page (#7954) @NicolasDorier
* **Webhooks**: Limit Greenfield delivery lists to the 100 most recent deliveries per webhook (#7928) @TChukwuleta

### Fixes

* **Payouts**: Resetting an in-progress payout to `AwaitingApproval` or `AwaitingPayment` now requires both permission to manage payouts and permission to create pull payments (#7964) @NicolasDorier
* **Lightning**: Restore `certthumbprint` support for server administrators connecting directly to Lightning nodes over HTTPS (#7939) @NicolasDorier
* **Lightning**: Hide invoice preimages in Greenfield responses until the corresponding Lightning payment settles (#7948) @ostermayer @NicolasDorier
* **Core Lightning**: Honor the configured routing fee percentage even when the resulting limit is below 5 sats ([BTCPayServer.Lightning#234](https://github.com/btcpayserver/BTCPayServer.Lightning/pull/234)) @NicolasDorier
* **Lightning**: Handle long invoices with invalid checksums and reject invoices for the wrong network on Signet and Testnet4 ([BTCPayServer.Lightning#231](https://github.com/btcpayserver/BTCPayServer.Lightning/pull/231), [#232](https://github.com/btcpayserver/BTCPayServer.Lightning/pull/232)) @maydalabs
* **On-chain fees**: Round fractional fees up to the next satoshi for automated payouts and fee bumps. Sending from the wallet requires NBXplorer 2.6.27 or later for the same fix (#7953) @NicolasDorier
* **Point of Sale**: Let staff who can view the store's invoices ring up consecutive sales without hitting the public invoice rate limit (#7839) @ostermayer
* **Exchange rates**: Restore Kraken's Nano (`XNO_USD`) rate (#7936) @dhyabi2
* **Exchange rates**: Fix missing USDT and USDC rates on CoinDCX and Luno, and restore CoinDCX pairs with longer currency codes such as `MATIC_INR` (#7941 #7961) @dhyabi2
* **Server settings**: Preserve the default store role when saving server policies (#7950) @NicolasDorier
* **Server administration**: Prevent revoking approval for the last enabled administrator through the dashboard or Greenfield API (#7960) @TChukwuleta
* **Plugins**: Restore compatibility with plugins that generate sign-in codes using a user ID (#7959) @NicolasDorier
* **Greenfield**: Rate-limit requests to add store users and resend invitations (#7943) @TChukwuleta
* **API keys**: Apply path restrictions to legacy Greenfield requests using the canonical paths listed in `/docs`. Write key management rules against `/api/v1/api-keys` and use standard method IDs such as `BTC-CHAIN` and `BTC-LN` in requests with path-restricted keys (#7947 #7963) @NicolasDorier
* **Boltcards**: Require a reset on the current pull payment before moving a card to another pull payment. Greenfield clients must use `onExisting=Reset` with the card’s `LNURLW` to retrieve reset keys or `onExisting=UpdateVersion` to reprogram a linked card (#7957) @NicolasDorier
* **Forms**: Limit field names to 256 characters, including parent fieldset names and the underscores separating them @NicolasDorier
* **Checkout**: Limit Point of Sale cart data and form responses to 262,144 characters per field. Apply the same limit to Crowdfund form responses (#7951) @NicolasDorier
* **Point of Sale**: Enforce the 30-character payment button label limit in Greenfield and shorten longer labels on the storefront (#7951) @NicolasDorier
* **Notifications**: Ignore duplicate and unknown notification types when saving preferences (#7951) @NicolasDorier

## 2.5.0

You can also read the [2.5.0 release announcement](https://blog.btcpayserver.org/btcpay-server-2-5-0/).

Since 2.4.7, we have closed **181 security advisory reports** covering BTCPay Server and BTCPayServer.Lightning.

Thank you to **Anthropic's [OSS Scanner program](https://github.com/anthropics/oss-scanner)** (@oss-scanner) and the reporters who contributed to this review: @0xGenesi, @456765445681, @arefki, @carcabot, @DianaFoxington, @DicksonWu654, @furious-taro, @Heru1933, @hokvo, @Larslllllll, @let-the-dreamers-rise, @lmtlssss, @MrHodlX, @Nuhiat-Arefin, @ostermayer, @OverHzn, @roblittle083-byte, @superbot-helper, @tcp-raw, @tokenistq, @whp-wessel, and @xzensuai.

### Breaking changes

* **Translations**: Remove language fallback chains; translation dictionaries no longer inherit from another language.
* **Checkout**: Remove the language selector from the checkout page; configure the storefront language in store settings instead (#7828) @TChukwuleta
* **Upgrades**: Require servers older than 2.0.0 to upgrade to 2.0.x before upgrading to this release (#7852) @NicolasDorier
* **Checkout translations**: No longer bundle non-English checkout translations. Download the appropriate language pack under **Server Settings > Translations** if the merchants use a language other than English. After upgrading to 2.5.0, update installed language packs to get the latest translations (#7828) @TChukwuleta
* **On-chain payments**: Require at least one confirmation before settling invoices, including for stores previously accepting unconfirmed payments @Kukks
* **Payjoin**: Remove Payjoin sending and receiving support, including related settings and API options (#7899) @NicolasDorier
* **File storage**: Remove Amazon S3, Azure Blob Storage, and Google Cloud Storage backends; store uploads locally without additional setup. Operators using cloud storage must move existing files to local storage (#7848) @NicolasDorier

### New features

* **Server administration**: Add an opt-in `disableui` mode to disable account and administration UI while keeping APIs and public payment flows available (#7913) @NicolasDorier
* **Translations**: Add per-account language preferences (#7616) @TChukwuleta
* **Translations**: Add a storefront language setting that applies to customer-facing pages, including checkout, receipts, Payment Requests, Point of Sale, Crowdfund, and subscriptions. Migrate recognized legacy checkout language preferences when no storefront language is set (#7656 #7675 #7815 #7828) @TChukwuleta @NicolasDorier
* **Translations**: Let users correct translations without losing their changes when updating language packs @NicolasDorier
* **API Keys**: Add optional expiration dates and restrictions by request path and HTTP method (#7892 #7906) @NicolasDorier
* **Greenfield**: Add APIs to list, install, update, enable, disable, and uninstall plugins (#7903) @NicolasDorier
* **Greenfield**: Expose the exchange rates recorded when an invoice was created (#7857) @im-xiangda-li
* **Greenfield**: Add a read-only on-chain wallet metadata API exposing the wallet label, output descriptor, derivation scheme, and account public keys (#7897) @NicolasDorier
* **Lightning**: Support Core Lightning's built-in REST API ([BTCPayServer.Lightning#219](https://github.com/btcpayserver/BTCPayServer.Lightning/pull/219), #7846) @ostermayer
* **Invoices**: Make public invoice and receipt link expiration configurable per store; use `0` for indefinite access (#7818) @NicolasDorier

### Improvements

* **Wallet**: Show output descriptors in wallet settings (#7896) @NicolasDorier
* **Wallet**: Highlight the final broadcast step and warn when leaving a signed transaction without sending it (#7868) @NicolasDorier
* **Plugins**: Simplify the installed plugins page with clearer status, updates, pending actions, failure details, and a Browse plugins button (#7902) @thgO-O @NicolasDorier
* **Checkout settings**: Explain how unified QR codes combine on-chain and Lightning payments (#7778) @Psycarlo
* **Subscriptions**: Keep other subscriptions responsive when one store's payment service is slow (#7887) @NicolasDorier

### Fixes

* **Lightning payouts**: Prevent duplicate payouts when payment results are delayed or uncertain (#7851 #7874) @NicolasDorier
* **Lightning**: Correct LNDHub payment status reporting (#7850 #7889) @NicolasDorier
* **Bitcoin fees**: Keep fee estimates updating after temporary connection failures (#7859) @im-xiangda-li
* **Refunds**: Prevent duplicate refunds while an existing refund remains unarchived, except for custom refunds @Kukks
* **Refunds**: Fix rounding in custom refunds and ensure the preview matches the refunded amount (#7929) @efeesrefinal @NicolasDorier
* **Payouts**: Exclude the store's exchange-rate spread when calculating payout amounts @Kukks
* **Payout processors**: Reject unsupported payout methods when configuring automated payouts through Greenfield @NicolasDorier
* **Invoices**: Report failed manual status changes instead of showing success (#7800) @blurman-ai
* **Invoices**: Correct payment totals when fees exceed the payment amount (#7888) @NicolasDorier
* **Payment Requests**: Reopen expired requests when their expiration is extended into the future (#7809) @efeesrefinal
* **Payment Requests**: Keep merchant email addresses and internal reference IDs out of public responses (#7888) @NicolasDorier
* **Point of Sale**: Prevent inventory from being returned twice when an expired invoice is marked invalid (#7780) @tumutech
* **Point of Sale**: Account for item quantities correctly in sales totals and statistics (#7882) @NicolasDorier
* **Forms**: Show an error when a selected form option has no matching price instead of charging an unintended amount (#7895) @NicolasDorier
* **LNURL**: Respect Crowdfund availability and fundraising limits, and report payment status correctly (#7891) @NicolasDorier
* **LNURL**: Keep advertised minimum and maximum payment amounts consistent (#7864) @NicolasDorier
* **LNURL payouts**: Fix connections to onion destinations through Tor @NicolasDorier
* **Subscriptions**: Validate grace, trial, and reminder periods (#7802) @TChukwuleta
* **Subscriptions**: Fix the New subscriber button doing nothing when clicked (#7931) @NicolasDorier
* **Reports**: Fix sorting, including amount columns and sort direction, status badges, links, chart colors, and errors displaying some report fields (#7824 #7826 #7832 #7932) @ostermayer @NicolasDorier
* **Reports**: Prevent repeated reloads with some browser timezone settings (#7869) @maydalabs
* **Reports**: Prevent exported CSV values from being treated as spreadsheet formulas (#7819) @ostermayer
* **API Keys**: Fix View Usage for keys used across multiple stores and honor unchecked permissions during authorization (#7795 #7864) @tumutech @NicolasDorier
* **API Keys**: Prevent alternate API routes from bypassing API key restrictions (#7918) @NicolasDorier
* **Notifications**: Improve filtering and browsing through notification history (#7796 #7806) @efeesrefinal @NicolasDorier
* **Greenfield**: Fix missing wallet transactions when combining filters or browsing transaction history (#7810 #7864) @efeesrefinal @NicolasDorier
* **Greenfield client**: Fix invoice status filters with non-English regional settings (#7787) @efeesrefinal
* **Files**: Remove files from storage when deleting them through Greenfield (#7822) @ostermayer
* **Wallet**: Display import errors correctly and prevent invalid label colors from breaking wallet pages (#7889 #7891) @NicolasDorier
* **Wallet**: Keep hot wallets usable after updating their settings through the API @Kukks
* **Server settings**: Fix the Use current URL button clearing the server's Base URL @NicolasDorier
* **External services**: Fix connections using inline credentials or settings containing `=` (#7915) @harshitsaini17
* **Plugins**: Fix existing plugins failing to load after upgrading @NicolasDorier
* **Plugins**: Return to the plugin page when requesting a server restart (#7926) @thgO-O
* **Amounts**: Correct rounding when displaying negative amounts (#7782) @amartya1523
* **Security**: Strengthen protection against connections to private network services, including through store email settings (#7854 #7855 #7856 #7858) @NicolasDorier @furious-taro
* **Security**: Strengthen account restrictions, sign-out enforcement, and two-factor authentication (#7878 #7886 #7888 #7891) @Kukks @NicolasDorier
* **Invitations**: Hide invitation links from non-administrators when email confirmation is required @NicolasDorier
* **Webhooks**: Only allow users who can view an invoice to download its webhook delivery details @NicolasDorier
* **Crowdfund**: Stop sharing live payment updates for unpublished campaigns (#7922 #7925) @TChukwuleta @NicolasDorier
* **Security**: Prevent return links from redirecting users to another website @NicolasDorier
* **Payout permissions**: Require permission to create approved pull payments when scheduling wallet payouts or overriding payout exchange rates (#7888) @Kukks @NicolasDorier
* **Security**: Prevent malicious content from running in app editors and payment pages (#7847 #7877) @ostermayer @NicolasDorier
* **Security**: Strengthen protection against requests that could overload the server (#7853 #7872 #7876 #7880 #7881 #7882 #7884 #7901 #7904) @NicolasDorier
* **Email settings**: Limit repeated connection tests to prevent abuse @NicolasDorier
* **Lightning logs**: Keep connection credentials out of logs (#7898) @harshitsaini17

### Miscellaneous

* **Greenfield**: Remove legacy `/payment-methods/OnChain/{cryptoCode}` route rewrites; use `/payment-methods/{cryptoCode}-CHAIN` routes instead (#7905) @NicolasDorier
* **Checkout**: Remove the per-invoice `checkout.language` API option; use the store's language setting instead (#7815) @TChukwuleta
* **Apps**: Replace separate Point of Sale and Crowdfund language settings with the storefront language (#7860) @NicolasDorier
* **Wallet setup**: Remove the leftover RPC import option (#7875) @NicolasDorier

## 2.4.7

This bug-fix release addresses security, reliability, and payment-accounting issues. Updating is highly recommended, especially for servers shared by multiple merchants.

Thank you to **Anthropic** and its [OSS Scanner program](https://github.com/anthropics/oss-scanner) for reporting these findings and providing reproducers and proposed fixes.

This release fixes **85 security findings** from the scan, using the report's original severity ratings:

| Severity | Fixed findings |
|---|---:|
| Critical | 1 |
| High | 13 |
| Medium | 52 |
| Low | 19 |

These counts exclude findings already fixed in earlier releases, incomplete fixes, by-design or out-of-scope closures, and ordinary bugs. They include six Medium findings from the report's separately indexed already-public-upstream category. Details of Critical and High findings are intentionally omitted below.

### Security fixes

* **Payouts**: Prevent cancelled payouts from being reopened through state changes that bypass pull-payment limits (#7756) @NicolasDorier
* **Checkout forms**: Restrict payment-request, Point of Sale, and Crowdfund form selection to the owning store, while preserving built-in forms @Kukks
* **Invoice metadata**: Ignore JSON reference metadata that could interrupt payment detection (#7761) @NicolasDorier
* **BitPay API**: Apply the store's confirmation policy and expiry limits to anonymously created invoices (#7766 #7768) @NicolasDorier
* **BitPay API**: Limit invoice `posData` to 64 KiB before parsing to prevent excessive memory use @Kukks
* **BitPay API**: Require authentication when reading individual invoices instead of exposing buyer information through anonymous access @Kukks
* **Two-factor authentication**: Enforce authenticator attempt limits under concurrent login requests (#7770) @NicolasDorier
* **BitPay API**: Validate supplied tokens against the authenticated identity, including tokens in signed request bodies @NicolasDorier
* **App settings**: Prevent invalid Crowdfund and Point of Sale submissions from revealing another store's forms (#7754) @NicolasDorier
* **Crowdfund**: Reject invalid reset periods and oversized intervals; safely treat malformed saved reset settings as non-recurring and display that fallback consistently (#7764) @NicolasDorier
* **Global search**: Check invoice access against the store owning each search result @NicolasDorier
* **Wallet setup**: Avoid excessive processing when parsing derivation schemes containing many labels @NicolasDorier
* **Email Rules**: Restrict template placeholders to property and index paths of at most 256 characters, preventing expensive JSONPath expressions (#7770) @NicolasDorier
* **Public forms**: Prevent submitted values from changing the targets of read-only mirrored fields (#7757) @NicolasDorier
* **Greenfield**: Limit app listings to the stores permitted by the API key and the user's store roles (#7754) @NicolasDorier
* **Notifications**: Send invoice notifications only to store roles allowed to view invoices (#7762) @NicolasDorier
* **Invoices**: Avoid excessive database work when loading invoices with many payments and addresses (#7769) @NicolasDorier
* **Invoice monitoring**: Stop retaining complete invoice data for the full monitoring period, reducing memory use for large orders (#7761) @NicolasDorier
* **Reports**: Limit invoice reports to 500 additional metadata columns to prevent excessive memory use; further metadata columns are omitted @Kukks
* **LNURL-auth**: Expire registration and login challenges after five minutes and invalidate them when account security credentials change (#7762) @NicolasDorier
* **LNURL**: Use the configured public server address for saved payment callbacks rather than untrusted request headers (#7759) @NicolasDorier
* **Lightning**: Verify payment hashes before recording node-reported payments, preventing one store's node from interfering with another store's payment (#7758) @NicolasDorier
* **Lightning Addresses**: Stop indefinitely caching lookups for nonexistent usernames (#7762) @NicolasDorier
* **Monetization**: Preserve failed-login lockout protection for active subscribers by separating billing restrictions from password lockouts @NicolasDorier
* **On-chain payments**: Avoid repeatedly broadcasting the same transaction for every payment output during payment-state updates (#7761) @NicolasDorier
* **Private forms**: Require invoice-creation permission when submitting a store's private form (#7759) @NicolasDorier
* **LNURL payouts**: Limit downloaded LNURL responses to prevent excessive memory use during payout claims (#7761) @NicolasDorier
* **Greenfield**: Apply password-attempt lockouts when changing account credentials through the profile API (#7761) @NicolasDorier
* **Payment Requests**: Keep cloning within the authorized store so customer form answers cannot be read through another store's clone page (#7756) @NicolasDorier
* **Crowdfund and Payment Requests**: Render invoice-creation errors as text instead of interpreting them as HTML (#7759) @NicolasDorier
* **BitPay pairing**: Prevent pending pairing codes from being reassigned to another identity or store, including during concurrent requests (#7770) @NicolasDorier
* **Subscriptions**: Clear the previous plan's paid state during period-end changes so an unpaid Lifetime plan cannot remain active (#7756 #7763) @NicolasDorier
* **Point of Sale**: Keep uncharged top-up cart values out of receipts, tax metadata, sales totals, and item counts (#7772) @NicolasDorier
* **Point of Sale**: Apply configured forms and price adjustments to JSON orders; disable direct LNURL orders and the LNURL print view when a form is configured (#7770) @NicolasDorier
* **Point of Sale**: Prevent a cart containing an any-amount item from turning other items into an unpaid top-up (#7756 #7772) @NicolasDorier
* **Lightning configuration**: Avoid excessive processing of malformed legacy connection strings (#7742) @NicolasDorier
* **Payment processing**: Avoid repeatedly copying complete invoice data when many outputs pay the same invoice (#7759) @NicolasDorier
* **Templates**: Avoid excessive processing of malformed brace sequences in placeholders @NicolasDorier
* **Wallet setup**: Prevent excessive regular-expression processing when detecting output descriptors @NicolasDorier
* **Exchange rates**: Bound expanded rate-rule expressions to prevent excessive processing (#7762) @NicolasDorier
* **SSRF protection**: Validate onion hostnames strictly so malformed IPv6 addresses cannot bypass private-network restrictions (#7759) @NicolasDorier
* **Store branding**: Keep merchant-provided custom CSS off signed-in backend pages when applying store brand colors (#7754) @NicolasDorier
* **Subscriptions**: Round credited payments down to the currency's precision instead of over-crediting fractional amounts (#7762) @NicolasDorier
* **Subscriptions**: Bound credit and charge amounts and reject overflowing balances before they interrupt subscription processing (#7761) @NicolasDorier
* **Exchange rates**: Limit rate-rule input size, nesting, and complexity to prevent parser stack exhaustion (#7758) @NicolasDorier
* **Browser rendering**: Quote and encode shortened-text tooltips to prevent HTML attribute injection @NicolasDorier
* **Subscriptions**: Keep merchant-only plan listings and subscriber counts out of anonymous checkout responses (#7755) @NicolasDorier
* **Crowdfund**: Limit public email and redirect URL inputs before loading campaign history or creating invoices (#7772) @NicolasDorier
* **Payment accounting**: Safely bound extreme currency conversions before multiplication, preventing overflow from interrupting payment detection and reports (#7772) @NicolasDorier
* **Payment Request emails**: Keep internal notification recipients in BCC when emailing a buyer @Kukks
* **Wallet**: Avoid repeated PSBT finalization work on large transactions and update NBitcoin to 10.0.19 (#7765) @NicolasDorier
* **Subscriber portal**: Bound dashboard credit descriptions and avoid excessive regular-expression processing when displaying invoice links, including in existing descriptions (#7772) @NicolasDorier
* **Internal-node payouts**: Require an eligible, unrestricted administrator in the store before authorizing automated internal-node payments @Kukks
* **Stores**: Refresh invoicing eligibility when removing a store user, so stores with no active users stop creating invoices (#7757) @NicolasDorier
* **On-chain payouts**: Treat payments merely sending funds into the store wallet as external payments requiring merchant confirmation (#7764) @NicolasDorier
* **Plan checkout**: Recheck checkout state before creating an invoice to prevent duplicate invoices from concurrent submissions (#7756) @NicolasDorier
* **Boltcards**: Authenticate payment requests before updating replay counters @NicolasDorier
* **Registration emails**: Stop sending account-approval requests to disabled or otherwise access-restricted administrators @Kukks
* **Invoice creation**: Use only the authorized store when displaying the form or redisplaying invalid submissions (#7764) @NicolasDorier
* **Payment Requests**: Load contributing invoices only from the request's own store, avoiding work on unrelated stores' invoices (#7764) @NicolasDorier
* **LNURL**: Reject disabled Point of Sale items and Crowdfund perks (#7756) @NicolasDorier
* **LNURL-withdraw**: Stop polling the database when the requesting client disconnects (#7754) @NicolasDorier
* **Lightning connection tests**: Apply SSRF protection to the node-advertised destination used by the port check @Kukks
* **Invoice reports**: Handle malformed or non-numeric cart prices without failing the report (#7757) @NicolasDorier
* **On-chain payouts**: Restore the previous payout state and proof after an explicitly rejected broadcast so the payout can be retried @Kukks
* **Payment Requests**: Require an antiforgery-protected POST when archiving a request @Kukks
* **Sales reports**: Reject overflowing cart-line totals when reading stored invoice data, and bound newly submitted POS unit prices (#7764) @NicolasDorier
* **SMTP settings**: Reuse saved email passwords only when the SMTP hostname is unchanged, including dashboard Save/Test and API updates (#7768) @NicolasDorier
* **Payment Requests**: Save edits without overwriting concurrent changes to the owning store's settings (#7754) @NicolasDorier
* **Wallet receive addresses**: Invalidate cached addresses after wallet replacement, removal, or multisig setup, and check that cached addresses belong to the current wallet (#7768) @NicolasDorier
* **Stores**: Update active-user restrictions even when a store has no saved settings blob @Kukks

### Other fixes

* **Greenfield**: Honor the server policy restricting non-administrators to cold wallets when generating wallets (#7754) @NicolasDorier
* **Store settings**: Reject unsafe custom CSS URL schemes and suppress unsafe existing links (#7757) @NicolasDorier
* **Subscriptions**: Return subscriber information correctly while a plan change is scheduled (#7761) @NicolasDorier
* **Subscriptions**: Show the credit balance for the requested currency (#7747) @NicolasDorier
* **Subscriptions**: Do not refund already-used grace days after a renewal followed by a plan change (#7763) @NicolasDorier
* **Payout processors**: Prevent duplicate processor configurations from concurrent updates (#7763) @NicolasDorier
* **Registration**: Apply the registration rate limit to web registration and Monetization signup submissions (#7771) @NicolasDorier @Kukks
* **Payouts**: Render only HTTP/HTTPS source and proof links, and tolerate non-string source metadata (#7771) @NicolasDorier
* **Point of Sale**: Deduct the correct inventory quantity for multi-unit orders @Kukks
* **Forms**: Reject empty or disabled dropdown choices that are not valid options (#7758) @NicolasDorier
* **Subscriptions**: Load the new-subscriber modal correctly @NicolasDorier
* **Payment Requests**: Restore label selection for roles without store-settings access and correct expiry-date formatting @NicolasDorier
* **LNURL-auth**: Handle polling responses without submitting the login form or completing registration on an error @NicolasDorier
* **Greenfield documentation**: Correct subscription-credit currency references, update the API documentation viewer, and fix nullable enum and payment-method schemas (#7737 #7764) @maydalabs @NicolasDorier

### Miscellaneous

* **Invoice creation**: Remove the legacy `/invoices/create` GET and POST routes; use `/stores/{storeId}/invoices/create` instead (#7764) @NicolasDorier
* **Plugins**: Deprecate `GetInvoicesForPaymentRequest(string, ...)` in favor of the overload accepting the payment request; the old overload remains available (#7764) @NicolasDorier
* **Translations**: Update translations @NicolasDorier

## 2.4.6

This release includes broad security hardening for API permissions, untrusted input, generated links, and browser actions.

### Breaking changes

* **Invoice email notifications**: Remove the legacy per-invoice `notificationEmail` option; use merchant-controlled email rules instead (#7672) @NicolasDorier

### New features

* **Maintenance**: Show live output, progress, and failure details while changing domains, restarting services, cleaning Docker images, or updating BTCPay Server (#7720) @NicolasDorier
* **Plugins**: Show persistent diagnostics for plugins automatically disabled after startup or runtime failures (#7708) @NicolasDorier

### Improvements

* **Wallet**: Clarify transaction filters, import and export actions, responsive layout, and fee-bump actions (#7470) @dstrukt
* **QR codes**: Add a white margin to improve scanning in dark mode (#7735) @NicolasDorier
* **Checkout settings**: Show readable payment method names instead of internal IDs (#7676) @Psycarlo
* **Invoices**: Load recent invoice lists significantly faster on large servers (#7707) @NicolasDorier
* **Bitcoin fees**: Prefer fee estimates from the connected Bitcoin Core node (#7682) @NicolasDorier
* **Generated links**: Consistently use the configured public server URL (#7661 #7662 #7663) @NicolasDorier

### Fixes

* **Runtime security**: Update .NET and the Ubuntu container trust store to fix the [Brotli decoder vulnerability (CVE-2026-111497)](https://github.com/dotnet/announcements/issues/494) and distrust certificates affected by the [eMudhra CA key compromise](https://ubuntu.com/blog/emudhra-ca-compromise-fixes-available) @NicolasDorier
* **API Keys**: Prevent server errors when API key permission forms are incomplete (#7733) @NicolasDorier
* **Basic authentication**: Allow Greenfield API access when account passwords contain colons (#7736) @NicolasDorier
* **Public forms**: Keep Crowdfund, Point of Sale, and Payment Request forms on their original route when validation fails (#7716) @NicolasDorier
* **Lightning payouts**: Complete LNDHub-on-LNbits payouts correctly, retain pending payment proofs when lookups return no result, and round LNURL payouts down to whole satoshis (#7653 #7679 #7703) @NicolasDorier @shin4141
* **LNURL**: Preserve URI casing in payment and authentication QR codes, and require settled payments during verification (#7681) @NicolasDorier
* **Email Rules**: Limit rendered messages to 100 recipients and handle empty recipient placeholders without interrupting other rules (#7690 #7718) @Kukks @comwanga
* **Subscriptions**: Prevent new subscriptions from taking control of existing accounts, protect administrators from subscriber lockouts, and make concurrent credit updates atomic (#7654 #7660 #7700) @NicolasDorier @Kukks
* **Templates**: Preserve unsupported placeholders in configured URLs, descriptions, and labels (#7717) @NicolasDorier
* **Security hardening**: Strengthen store permissions, browser actions, external URLs, Payjoin requests, and untrusted input across APIs, wallets, forms, subscriptions, webhooks, and apps (#7658 #7659 #7664 #7665 #7666 #7667 #7669 #7686 #7687 #7688 #7689 #7692 #7693 #7694 #7695 #7696 #7701 #7713 #7722 #7723) @NicolasDorier @Kukks
* **HTML customization**: Apply stricter sanitization to custom HTML and CSS, while preserving rich media for merchant-authored public app and payment descriptions (#7726) @NicolasDorier
* **Authentication**: Require protected POST requests for logout; direct links and bookmarks to `/logout` no longer sign users out (#7704) @NicolasDorier
* **Redirect URLs**: Accept only absolute HTTP or HTTPS redirect URLs in API key authorization and Greenfield or BitPay-compatible invoice requests (#7714 #7721 #7729) @NicolasDorier @tumutech
* **API Keys**: Keep restricted API keys within their granted store and user permission scope, including when the key owner is a server administrator (#7684) @Kukks

Thanks to @iaohkut, bitcoinbazar21 and Nikhil Agrawal for responsibly disclosing security issues fixed in this release.

## 2.4.5

### Breaking changes

* **Outbound HTTP requests**: Block private-network destinations for Lightning connections, LNURL requests, invoice notification URLs, and webhooks by default to prevent SSRF. Operators using private services must [allow them with `ssrfexceptions`](https://docs.btcpayserver.org/Operators/#allow-private-outbound-destinations) (#7581 #7626 #7627 #7635 #7636 #7637 #7638 #7644 #7646) @NicolasDorier
* **Refunds**: Employees without permission to create approved pull payments can no longer auto-approve invoice overpayment refunds; another user must approve the payout (#7649) @NicolasDorier
* **Invoices**: Hide checkout, status, and receipt information from public endpoints one month after monitoring ends; users with invoice-view permission retain access (#7651) @NicolasDorier

### New features

* **Greenfield**: Add APIs for discovering and running store reports (#7608) @NicolasDorier
* **Plugins**: Simplify registering and migrating plugin-owned EF Core database contexts (#7611) @NicolasDorier
* **Invoices**: Add the `btcpay.store.canmanageinvoicestatus` permission for marking invoices as settled or invalid (#7643) @NicolasDorier
* **Access Tokens**: Add the `btcpay.store.canmanagelegacyaccesstokens` permission for managing legacy BitPay-compatible tokens and pairing requests (#7502 #7612 #7631) @okjodom @NicolasDorier

### Fixes

* **Invoices**: Avoid invoice creation crashes when a payment method reuses another invoice's destination ([btcpayserver-monero-plugin#57](https://github.com/btcpay-monero/btcpayserver-monero-plugin/issues/57), #7483) @CaMoPeZzz
* **Invoices**: Keep invoice searches scoped to the current store (#7599) @NicolasDorier
* **Invoices**: Require antiforgery validation when changing invoice status in the browser (#7643) @NicolasDorier
* **Payouts**: Complete payouts and send update webhooks when an RBF replacement confirms (#7625 #7641) @NicolasDorier
* **Payouts**: Scope payout payment actions to the current store (#7642) @NicolasDorier
* **Refunds**: Calculate refundable and overpaid amounts only from settled payments (#7600) @NicolasDorier
* **Refunds**: Require permission to create approved pull payments before auto-approving invoice overpayment refunds (#7649) @NicolasDorier
* **Reports**: Correct All Time and rolling date ranges (#7608) @NicolasDorier
* **Lightning**: Persist replacement invoices before canceling previous invoices to keep payments available when replacement fails (#7630) @NicolasDorier
* **Lightning**: Use LND's WebSocket invoice subscription instead of long polling (#7621) @NicolasDorier
* **Lightning**: Use only the authorized store when redisplaying setup and settings forms (#7618) @Team1-dev
* **Generated links**: Use the configured server Base URL for account, password-reset, and store-invitation links, and reject non-HTTP(S) Base URLs (#7590 #7628) @NicolasDorier
* **Store settings**: Accept only absolute HTTP or HTTPS Store Website URLs in the UI and Greenfield API (#7604) @NicolasDorier, reported by @gn00295120
* **API Keys**: Show an error instead of a server error when confirming a removed API key (#7568 #7570) @monasco
* **Access Tokens**: Keep failed token revocations scoped to the authorized store (#7629) @NicolasDorier
* **Server users**: Return Not Found instead of a server error when sending a verification email to a deleted user (#7571 #7572) @monasco
* **Plugins**: Run registered plugin database migrations reliably during startup (#7588) @NicolasDorier

### Improvements

* **Invoices**: Create invoices noticeably faster by avoiding unnecessary Lightning node and on-chain fee lookups (#7632 #7633 #7634) @NicolasDorier, reported by @bigg-bb
* **Access Tokens**: Warn against using legacy BitPay-compatible tokens for new integrations (#7624) @NicolasDorier
* **Server settings**: Organize administration pages into clearer labeled sections (#7501) @dstrukt
* **Server administration**: Refresh `btcpay-host` deployment capabilities on `SIGHUP` without restarting BTCPay Server (#7576) @NicolasDorier
* **LND**: Warn administrators when Docker's LND REST or gRPC endpoint is available but its reverse-proxy route is disabled (#7593) @NicolasDorier
* **Receipts**: Show the original invoice amount alongside the amount paid on overpaid receipts (#7595 #7597) @NicolasDorier
* **Documentation**: Rewrite the plugin development guides to make plugins easier to build with coding agents (#7598) @NicolasDorier

### Miscellaneous

* **Invoices**: Deprecate invoice notification URLs in favor of webhooks and remove the notification URL from manual invoice creation (#7647) @NicolasDorier

## 2.4.4

### Breaking changes

* **Checkout**: NFC payments are now disabled by default. Enable them under Store Settings > Checkout Experience. This change was introduced in 2.4.3 but was missing from its release notes. @rockstardev
* **Invoices**: Block zero-amount invoices by default. Stores can allow them in their settings (#7514) @NicolasDorier
* **Boltcards**: Remove the desktop smartcard setup and open the Boltcard app instead (#7515) @NicolasDorier
* **Store users**: Users must accept an invitation before joining a store (#7519) @dstrukt
* **Point of Sale**: Remove the per-request `notificationUrl`. Invoices now use the app's configured notification URL @Kukks
* **Server administration**: Remove legacy SSH settings and add deployment-provided `btcpay-host` integration, including `btcpay-host env` ([documentation](https://docs.btcpayserver.org/Operators/host-integration/#host-integration)) (#7511 #7543) @NicolasDorier
* **API Keys**: Use API key IDs instead of secrets for Greenfield API revocation (#7561) @NicolasDorier
* **Bitpay API**: Remove legacy BitPay Basic-auth API keys (#7561) @NicolasDorier

### New features

* **Stores**: Add invitations for store users (#7519) @dstrukt
* **Email Rules**: Add `StoreInvitePending` and `StoreUserJoined` triggers (#7519) @dstrukt
* **Rates**: Support the Chilean Unidad de Fomento by recommending Bitpay for the `CLF` currency (#7522) @Shuaibu78

### Fixes

* **Crowdfund**: Keep the main image and last-updated date when contributions change (#7487) @inauman
* **Reports**: Display short values correctly and hide broken explorer links (#7506) @Psycarlo
* **Invoices**: Require permission to change an invoice's state (#7514) @NicolasDorier
* **Wallet**: Show an empty label instead of the wallet derivation scheme (#7521) @TChukwuleta
* **Plugins**: Show details and install actions for unlisted plugins found through search or direct links (#7524) @thgO-O
* **Point of Sale**: Fix checkout when products share the same title (#7540) @comwanga
* **Rates**: Replace the unavailable CryptoMarket provider with Notbank and update existing rate rules (#7526) @NicolasDorier
* **Rates**: Ignore invalid BTCTurk prices where the bid is higher than the ask @NicolasDorier
* **Payment Requests**: Do not add empty reference IDs to invoice searches @NicolasDorier
* Log users out immediately when they are demoted, disabled, unapproved, or have their email confirmation revoked (#7529) @NicolasDorier
* Keep monetization subscriptions from re-enabling accounts disabled by an administrator (#7523) @TChukwuleta
* **Greenfield**: Prevent restricted API keys from creating unrestricted keys (#7531) @NicolasDorier
* **Greenfield**: Prevent disabling the last active server administrator (#7541) @TChukwuleta
* **Greenfield**: Honor the server policy that lets store owners add users without invitations (#7565) @NicolasDorier
* **Stores**: Block unsafe support links to prevent script injection (#7537) @TChukwuleta
* **API Keys**: Keep new API keys out of authorization redirect URLs (#7542) @TChukwuleta
* **Maintenance**: Validate hostnames before changing a domain @NicolasDorier
* **Account security**: Require the current password when changing an account email (low impact, reported by llen)

### Improvements

* **Reports**: Sort invoice report rows from oldest to newest (#7512) @kevin-ta
* **Rates**: Request only supported currency pairs from Kraken (#7472) @ZenulAbidin
* **Plugins**: Allow payment methods to validate settings for the current store (#7513) @NicolasDorier
* **Greenfield SDK**: Safely encode values in API URLs (#7530) @NicolasDorier
* Hide breadcrumbs that only repeat the page title (#7517) @NicolasDorier
* **Monetization**: Show a useful message instead of a 404 when Manage billing is unavailable (#7516) @NicolasDorier
* **API Keys**: Store API key hashes instead of plaintext secrets and show key IDs and creation dates (#7561) @NicolasDorier

## 2.4.3

This is a security release; updating is recommended for servers shared with many users.

## 2.4.2

This release contains fix of a critical vulnerability that is being actively exploited. You need to update as fast as you can.
We recommend integrators to also update NBXplorer to version 2.6.10.

Those have been reported to us by @brunoerg and @benthecarman from the Bitcoin Red Team effort.

### Breaking change

* Greenfield: Disable Basic authentication by default five minutes after account creation, with opt-in available through account settings and the API (#7492) @NicolasDorier

We are not aware of any user impacted by this breaking change, as API Keys authentication is generally used.

### New features

* Wallet: Allow hiding, showing, and reordering transaction table columns (#7474) @dstrukt

### Fixes

* Wallet: Improve multisig PSBT signing and finalization reliability, including compatibility with newer HWI and Jade firmware versions (#7484 #7488) @rockstardev
* Fix RTL stylesheets not loading correctly (#7482) @teamssUTXO
* Fix TOTP two-factor authentication bypass via Greenfield Basic authentication (#7491) @NicolasDorier

### Improvements

* Improve the layout and readability of store settings pages (#7448) @dstrukt
* Payment Requests: Rate limit public invoice creation @NicolasDorier

## 2.4.1

### New features

* Plugins: Improve the plugin directory page (#7381) @thgO-O
* Wallet: Add BIP-329 label import (#7457) @atharrva01
* Invoices: Add editable invoice comments, including Greenfield API and report export support (#7444) @dstrukt
* Email Rules: Add a new trigger for invoice refunds (#7374) @Abhijay007
* Greenfield: Support `payoutMethods` array when refunding invoices (#7413) @atharrva01
* Greenfield: Support `includePaymentMethods` on get invoice (#7426) @atharrva01
* Allow time zone configuration in date range selectors (#7424) @NicolasDorier
* Add more relevant default date range filters such as `This month`, `This week`, `This quarter` (#7424) @NicolasDorier
* Adapt the UI for Right-To-Left (RTL) languages such as Arabic, Hebrew, and Persian (#7428) @teamssUTXO @AdilElFarissi

### Fixes

* Fix Boltcard payments that stopped working @Kukks
* Fix LNDHub not being enabled by default (#7418) @NicolasDorier
* Fix server admins unable to view a user's store @NicolasDorier
* Fix NBXplorer error rendering (#7421) @MichaelRihani
* Fix plugin command processing crash on Windows (#7422) @Kukks
* Fix DASH default rate calculation and use Kraken for DASH rates (#7446) @NicolasDorier @ktechmidas
* Fix untranslated Blazor UI strings (#7423) @Wiredancer
* Pull Payments: Return 404 instead of 500 when opening payouts for a missing Pull Payment (#7429) @atharrva01
* Greenfield: Unnest payout-related routes by making `storeId` optional. (#7433) @atharrva01
* Wallet: Allow recommended fees below 1 sat/vbyte on the send screen (#7437) @NicolasDorier
* Wallet: Refresh label filter dropdown after adding labels inline (#7436) @TowyTowy
* Fix Custom Range formatting in the date range selector (#7439) @NicolasDorier
* Fix Core Lightning compatibility issues (#7449) @NicolasDorier
* Fix Boltcards payments @NicolasDorier
* Fix  Core lightning fundchannel feerate by passing NBitcoin FeePerK value directly as perkb. (#7449) @thgO-O
* Fix c-lightning MaxFeePercent being sent to xpay in satoshi instead of millisatoshi (#7449) @TowyTowy
* Fix the `Mark as seen` button in the notification list (#7424) @NicolasDorier
* Fix incorrect date range filtering across DST boundaries (#7424) @NicolasDorier

### Improvements

* Use the browser's preferred hour format in the date time picker (#7424) @NicolasDorier
* Add a Manage Labels link to Bitcoin Wallet labels (#7435) @NicolasDorier
* Unify reports’ page time range selection (#7438) @NicolasDorier
* Add tooltips to global navigation icons (#7443) @Pavlenex
* Standardize topbar dropdown menus (#7425) @thgO-O
* Improve topbar visual separation (#7445) @Pavlenex
* Keep store settings navigation expanded and highlighted on subpages (#7452) @dstrukt
* Remove misleading error logs on the first installation @NicolasDorier
* Make global search more forgiving (#7461) @NicolasDorier
* Update default global search bar suggestions (#7466) @NicolasDorier

## 2.4.0

See the [blog post announcement](https://blog.btcpayserver.org/btcpay-server-2-4-0/).

### Breaking changes

* LNBank and Lightning Charge backends are no longer supported.
* If you use Boltcards Extension or Shopify v2 plugins, you will need to upgrade to the latest version of the plugin.

### New features

* Add multisig wallet setup (#7218) @thgO-O
* Add a global search bar to improve navigation (#7183) @NicolasDorier
* Add loginless and passwordless passkey authentication (#7172) @bitcoinbrisbane @NicolasDorier
* Add more granular permissions for wallet management (#7357) @thgO-O
* Subscription: Allow credit refunds via Pull Payments (#7284) @TChukwuleta
* Subscription: Allow subscribers and customers to modify their notification email in the portal (#7300) @TChukwuleta
* Point of Sale: Add configuration for tax on tips (#7298) @TChukwuleta
* Point of Sale: Allow merchants to configure tax inclusion or exclusion (#7290) @TChukwuleta
* Wallet: Add transaction search and date filters (#7133) @Sup3rlativ3
* Add Bitcoin.co.ke rate provider (#7370) @sixside
* Allow setting the maximum number of stores per user (#7320) @Abhijay007
* Allow server admins to specify whether invited users subscribe to monetization (#7318) @TChukwuleta
* Add separate `CanSendStoreEmail` permission for the store email API (#7345) @Abhijay007
* Can bulk archive pull payments (#7400) @TChukwuleta

### Fixes

* Fix: Archiving invoices with a custom range filter returned error 403 (#7383 #7386) @NicolasDorier
* Fix invalid Yadio rate handling (#7377) @BuffaloDyl
* Fix iOS touch lockup on Keypad Point of Sale item buttons (#7379) @Wiredancer
* Fix a corrupted table in the "Enter your xpub" screen @NicolasDorier
* Fix searched text corrupting the search filter (#7338) @NicolasDorier
* Fix BTCPay Server hanging on shutdown when Bitcoin support is disabled @NicolasDorier
* Prevent 2FA code submission when the authenticator is not configured @NicolasDorier
* Invoice Date Filter - Date Selector Widget closes the month list when clicked (#7384 #7388) @senutpal
* Invoice Date Filter - Date Selector Widget had month dropdown with white text on a white background in Dark Mode (#7385) @senutpal
* Refunds and pull payments were unable to make payments from LND 0.21.0 (https://github.com/btcpayserver/BTCPayServer.Lightning/pull/178) @warioishere
* Uninstall button is missing for language packs (#7390 #7392) @teamssUTXO
* Lightning invoice silently dropped when the node doesn't return amount on reconnection (#7402) @atharrva01
* The Server Policies page would timeout when the server had too many apps (#7406) @NicolasDorier
* Fix support for Core lightning 26.06 (#7412) @NicolasDorier

### Improvements

* Show missing permissions on the 403 page (#7387) @NicolasDorier
* Adds inline QR and copy actions to the `Store Id` field on the Store Settings page. (#7396) @BuffaloDyl
* Unnest UI routes for Pull Requests, Pull Payments, Invoices, and Apps (#7368) @NicolasDorier
* Improve language pack selection (#7347) @teamssUTXO
* Display Bylls as Bull Bitcoin in rate sources (#7364) @BullishNode

### Miscellaneous

* Remove deprecated Shopify Scripts integration (#6608) @NicolasDorier
* Deprecate LCAD (#7363) @BullishNode
* Remove support of some lightning backends: Lightning Charge, LNDHub, LNBank.

## 2.3.9

### Fixes

* Fix: Server not recovering after a plugin crash (#7335) @NicolasDorier
* Fix: Xpub became unparseable in 2.3.8 (#7334) @NicolasDorier

## 2.3.8

### New Features

* API/Subscriptions: Add update offering route (#7296) @NicolasDorier
* API/Subscriptions: Add update offering plan (#7297) @NicolasDorier
* PoS: View-only store users can browse login links and invoices from the Update PoS page (#7305) @NicolasDorier
* PoS: Store users can now generate a login QR code for any other store user (#7303) @NicolasDorier
* Add LUD-21 (LNURL-pay Verify) support (#7250) @r0ckstardev
* Add reporting for subscriptions (#7299) @TChukwuleta

### Fixes

* Fix: Reserved addresses page should not show addresses from old wallets (#7304) @thgO-O
* Fix: QR code logins should not expire after only a few hours (#6801 #7293) @TChukwuleta
* Fix: Avoid double translation of already localized view content (#7314 #7315) @Sanja22B
* Fix: Phoenixd incorrectly marks payment as partial (#7325) @NicolasDorier
* Fix: Top-Up invoices paid by BOLT11 should become settled (#7322 #7323) @notraiday

### Miscellaneous

* Remove support for importing keys to Bitcoin wallet via RPC (#7307) @NicolasDorier

## 2.3.7

This release is the first release using .NET 10.
We invite plugin developers to [follow our guide](https://blog.btcpayserver.org/migrating-to-net10/) for a smoother migration.

We recommend that users update their plugins after upgrading to 2.3.7.

### New Features

* Wallets: Add the ability to add comment to the transaction on the Send view (#6687 #7265) @Abhijay007
* Subscriptions: Add manual subscription date editing for admins (#7231 #7257) @Abhijay007
* Invoices: When the lightning provider supports it, top-up invoices now generate an amount-less BOLT11 instead of LNURL. (#7263) @bigg-bb
* Plugins: Add the Update button to the disabled plugins section (#7051 #7260) @rollforsats
* Subscriptions: SubscriberDisabled webhook now includes the reason why the subscriber has been disabled (#7270) @NicolasDorier
* Greenfield: Implement UpdateCrowdfundApp endpoint and client method (#7202) @webiumsk
* Subscriptions/API: Can delete subscribers via UI and API (#7206 #7254) @NicolasDorier
* Invoices: Add RTL Language support (Arabic, Hebrew, and Farsi) for invoice checkout (#444 #7259) @Abhijay007
* Invoices: Show payment method on receipt (#7174 #7226) @TChukwuleta
* Subscriptions: Allow upgrade/downgrade at the period end (#7147 #7258) @TChukwuleta

### Fixes

* Fix: If an admin was accessing a user's store from a user list, it was returning error 404 @NicolasDorier
* Emails: skip SMTP AUTH when Login and Password are empty (#7267 #7269) @ThomsenDrake
* Fix: Wallet balance time period switch was broken (#7246 #7247) @Abhijay007
* Exclude trial subscribers from monthly revenue (#7272 #7273) @Abhijay007

## 2.3.6

### New Features

* Wallets: Add filtering using search bar on the label filter dropdown when labels exceed more than 20 (#7210 #7109) @rollforsats
* API: Include a payment method in the Get invoices endpoint (#6757 #2394) @TChukwuleta
* BTCPay Invoice Modal: Add a `paymentMethodId` parameter (#7209 #7208) @pwnfoo
* Security: Include API key permission analysis metadata (#6771 #3196) @TChukwuleta
* A plugin can now create new permission policies (#7215 #7156) @NicolasDorier

### Fixes

* Fix: Dashboard layout issues on mobile, regression from 2.3.5 (#7223 #7217) @NicolasDorier
* Fix: Subscriber portal sessions can be created again via API (#7200 #7198) @NicolasDorier
* Fix: Can't upgrade/downgrade a Lifetime subscription (#7194 #7193) @NicolasDorier

### Improvements

* Update Wasabi wallet folder access instructions (#7192) @nopara73
* Security: Apply CSRF protection globally to UI controllers (#7199) @NicolasDorier
* Update many missing translations from the language packs @Abhijay007

### Regression

* Revert: Dashboard: Support multi-crypto wallet balance widgets (#7223) @NicolasDorier

## 2.3.5

### New Features

* Allow BTCPay Server to start without any on-chain payment methods with `BTCPAY_NODEFAULTCHAIN` (#7180) @NicolasDorier
* Add custom textbox for checkout (#7182) @pavlenex
* Add CoinDCX rate provider for BTC/INR rates (#7173) @Abhijay007
* Add Desiboard rate provider for BTC/USD and BTC/INR rates (#7169) @Abhijay007
* Dashboard: Support multi-crypto wallet balance widgets (#7110) @Sup3rlativ3
* Ability to update a previously downloaded language pack (#7185) @Abhijay007

### Fixes

* Fix: Images in Point of Sale Cart doesn't show on mobile (#7190) @NicolasDorier
* Fix: Payments getting undetected on LND when the node restarted (#7176) @rockstardev
* Fix: Do not show claim button in pull payments if it is archived (#7154 #7167) @NicolasDorier
* Fix: Unable to edit roles when navigating from store level to Roles (#7157) @rockstardev

### Improvements

* Throttle Greenfield API calls with Basic auth (#7177) @NicolasDorier
* Added missing translations strings for various files (#6897) @Abhijay007

## 2.3.4

### New Features

* Set LUNO as the default exchange for ZAR currency @NicolasDorier
* Add a `deliveryTime` property to webhook deliveries in the API and UI (#7140) @NicolasDorier
* Add subscriber's metadata to email placeholders (#7150) @NicolasDorier

### Fixes

* Fix: Deleting webhooks could time out (#7151) @NicolasDorier
* Fix: Offering and Customer metadata email placeholders couldn't be used (#7150) @NicolasDorier
* Subscribers with enough credits were receiving payment reminder emails and not being automatically renewed (#7108) @NicolasDorier
* Fix scan-qrcode icon alignment (#7116) @Psycarlo
* Public node info page no longer lists local network IPs (#7131 #7028) @NicolasDorier
* Forms with an optional empty email field can now be submitted (#7117 #7134) @NicolasDorier
* Keypad POS now displays “Any amount” items correctly (#6697 #7137) @NicolasDorier
* `CanModifyInvoices` permission now includes viewing Lightning invoices for the store (#6867 #7138) @NicolasDorier
* Certain HTTP status codes no longer cause webhooks to be retried (#3146 #7139) @NicolasDorier

### Miscellaneous

* Test suite migrated from Selenium to Playwright @Abhijay007
* Add docs for subscriptions webhooks (#7149 #7152) @NicolasDorier

## 2.3.3

CoinGecko's API now mandates the use of an API Key for accessing rates.
Consequently, we've decided to discontinue support of CoinGecko-based rate sources.
For those who relied on CoinGecko, invoice creation will now fail, and you must choose an alternative rate provider.

In some circumstances, we were using CoinGecko rate providers to calculate the exchange rate (for example, for `LTC`).

### New features

* Cold wallet transaction support via Greenfield API (#7068) @Aeroverra
* Add Norwegian lang in the available language packs (https://github.com/btcpayserver/btcpayserver-translator/pull/12) @schjonhaug

### Bug fixes

* Fix: It shouldn't be possible to create an invoice when all store users are disabled (#7100) @NicolasDorier
* Fix: Remove CoinGecko and any rate source provided by them (#7096) @NicolasDorier
* Fix: Change the default rate source for LTC conversion from CoinGecko to Kraken. (#7096) @NicolasDorier
* Fix: In monetization, it was impossible to recreate a user with email of a previously deleted user (#7097 #7082) @NicolasDorier
* Fix: Backend translations would sometimes fail to load during startup (#7083) @NicolasDorier
* Fix: Subs plan checkout always showed 'per month' (#7080) @NicolasDorier
* Fix: Editing a plan subscription set the Currency back to USD (#7079) @NicolasDorier
* Fix: `Disable zero amount invoices` in PoS doesn't show when Keypad mode is selected (#7071) @NicolasDorier
* Fix: Adding labels payment requests would sometimes not work as expected (#7087) @thgO-O
* Fix: PSBT Scan via Camera was not closing the modal dialog when signing a multisig transaction (#6925 #7089) @NicolasDorier
* Fix: Selecting some rate source would crash the Stores/Rates page (#7095) @NicolasDorier

### Miscellaneous

* Include UI extension point for pos (#7073) @TChukwuleta
* CI: Make sure release commits are properly signed (#7077 #7069) @Abhijay007
* CI: Make sure the list of language packs available in the UI reflect the [translation repository](https://github.com/btcpayserver/btcpayserver-translator). @Abhijay007

## 2.3.2

This release fixes an important regression from `2.3.1` affecting support for payment methods other than BTC and Lightning.
It also fixes several bugs in the new subscriptions feature that have been reported since the last release.

### Bug fixes

* Fix: Alternative payment methods would not show on the invoice checkout when the BTC Unified QR code was enabled (#7053) @NicolasDorier
* Fix: Payment reminders were not sent to subscribers (#7055 #7064) @NicolasDorier
* Fix: In the UI, the prefilled email set when creating a new subscriber was ignored (#7059) @NicolasDorier
* Fix: The Subscriptions Mail tab did not always warn about unconfigured emails @NicolasDorier
* Fix: The QR code on the subscription plan checkout did not redirect to the correct page (#7054 #7058) @yemmyharry

### New features

* PoS: Ability to disable zero-amount invoices (#7035 #7066) @NicolasDorier

## 2.3.1

Some plugins such as Ecwid plugin would crash BTCPay Server at startup in a loop. (See [this issue](https://github.com/Nisaba/btcpayserver-plugins/issues/7))

This release fixes that issue.
If you experience this issue after upgrading to 2.3.0, you ne6772ed to update through command line. You can contact us on chat.btcpayserver.org, if you need some support.

### Bug fixes

* Fix: Lost server email settings after update to 2.3.0 (#7047 #7038) @NicolasDorier
* Disable all plugins when BTCPay Server crash during startup (#7046) @NicolasDorier
* Fix: When a user is deleted, the monetized subscriber should also be deleted (#7044 #7048) @NicolasDorier

### Improvements

* Hide payment method selector for single payment method invoices (#6980) @AshwinGajbhiye
* Show payment request title in wallet transaction tooltip (#6982) @AshwinGajbhiye

## 2.3.0

### New features

* Subscriptions: Allow merchants to accept recurring payments from customers. (#6922) @NicolasDorier
* Greenfield: Subscriptions API (#7022) @NicolasDorier
* Report: Add payment requests reports (#7015) @thgO-O @rockstardev
* Add better filtering capabilities to in the payment requests list (#7015) @thgO-O @rockstardev
* Ambassadors can monetize access to their server. (#6986) @NicolasDorier
* Ability to install [language packs](https://github.com/btcpayserver/btcpayserver-translator/tree/main/translations) for the backend UI. (#6943) @Abhijay007
* Email rules
    * Add a `Condition` field to allow more complex conditions for triggering emails. (#7016) @NicolasDorier
    * Add documentation for the various allowed placeholders. (#7016) @NicolasDorier
    * Add `CC` and `BCC` fields. (#6979) @NicolasDorier
    * The `Subject`, `To`, `CC`, and `BCC` fields now support placeholders. (#7016) @NicolasDorier
* Add the concept of Server Email Rules
    * Admins can customize the following server emails: `User: Password Reset Requested`, `User: Email Confirmation`, `User: Invitation`, `User: Account Approved`, `Admin: Approval Request`. (#6979) @NicolasDorier

### Bug fixes

* Fix: In Server Email, the rich text box (Summernote) was not saving changes in code view. (#6979) @NicolasDorier
* Work around a browser bug where SVG icons stop displaying when served from cache. (#7003) @NicolasDorier
* Fix: Denied 403 pages if denied access to the default store (#6976) @NicolasDorier
* Fix: A wallet report was showing a negative balance change in green (#6974) @NicolasDorier
* Log out users immediately when it is disabled (#6971) @NicolasDorier
* Fix: Unable to reset email settings (#6963) @NicolasDorier
* Fix: Unable to copy fiat amount in Invoice Checkout (#6933 #7036) @rockstardev

### Improvements

* Hide the wallet creation option when permissions are disabled. @rockstardev
* Improve the error message for invalid PSBTs in “Sign with Seed”. (#6920) @NicolasDorier
* Periodically clean up expired invoices, checkout plans, and portal sessions from the database. (#7018) @NicolasDorier

## 2.2.1

### Bug fixes

* Fix: Updating store settings would silently fail where there was a validation issue @NicolasDorier
* Fix: Ensure unlisted installed plugins appear as updatable (#6896 #6893) @thgO-O
* Fix: Icon spacing issues in multiple UI components (#6886 #6880) @bc1cindy
* Fix: In Wallet Send page, coin selection would unexpectedly also clear labels (#6885 #6883 #6676) @thgO-O
* Fix: Periodic tasks would sometimes stop firing (#6898) @NicolasDorier
* Fix: Date column header isn't aligned properly (#6914) @NicolasDorier

## 2.2.0

We recommend updating NBXplorer to version `2.5.28` to take full advantage of the features in this release.

**Breaking change:** This release renames and reorders the columns of the `Legacy Invoice Export`, now called `Invoice Export`. While we encourage you to utilize the updated report, we recognize this may disrupt workflows that rely on the old format.

If you need to restore the `Legacy Invoice Export`, install the `Legacy Invoice Export` plugin.

As a server administrator, go to `Manage Plugins`, search for `[LegacyInvoiceExport]`, install it, and restart your server.

### Features

* Renamed and reordered columns in the Invoice report (#6835) @NicolasDorier
* Export all invoice metadata in the Invoice report (#6835) @NicolasDorier
* Added wallet policy/miniscript support (#6765) @NicolasDorier
* Added transaction fee and fee rate information in the wallet transaction list and the wallet report (#6857) @NicolasDorier
* Added Tracking of exchange rate when a new transaction is detected in the wallet (#6841) @NicolasDorier
* Included rate information in the wallet transaction list, wallet report, and invoice report (#6841) @NicolasDorier
* Added ability to track additional rates via `Additional rates to track` in store settings (#6841) @NicolasDorier
* Fix crowdfund number formatting for non-English locales (#6865) @bc1cindy
* API: Added endpoint to retrieve invoice refund trigger data (#6818) @IzyPro
* API: Enabled fallback exchange rate via API (#6839) @Abhijay007
* Asking for confirmation to display QR code if user is store owner (#6878) @rockstardev
* Automatic installation of plugin dependencies (#6858 #6873) @NicolasDorier @thgO-O

### Bug Fixes

* Fixed line break rendering in dropdowns using html-translate (#6820) @bhola-dev58
* Fixed timezone mismatch in receipts (#6832 #6756) @thgO-O
* Fix: A plugin could not use types provided by another plugin. (#6851) @NicolasDorier
* Fix time icon spacing in wallet transactions header (#6877) @bc1cindy

### Improvements

* Improved responsiveness and UX of the Reporting page (#6846) @NicolasDorier
* Added a "Reporting" button for easier access to reports from the invoice and wallet transactions lists (#6841 #6835) @NicolasDorier

## 2.1.6

### Features

* Wallet: Ability to browse the addresses generated through the Receive tab (#6796) @thgO-O
* Allowed updating payment requests as settled (#6825 #6792) @Abhijay007

### Bug fixes

* Fix: After connection string replacement, lightning payment would not be detected for 1 min (#6822) @NicolasDorier
* Fix: In Email Rules show "Send the email to the buyer" checkbox only if trigger supports it (#6653 #6815) @AdamWroblewski
* Fix: Failure to sign with Vault when a PSBT size exceeds 32KB (#6809) @NicolasDorier
* Do not prevent the processing of other pending payouts if a store's lightning server is unresponsive @NicolasDorier

## 2.1.5

### Features

* Wallet: Enhance manual Coin Selection with advanced filters and improved UX (#6755 #6685) @thgO-O
* Added "Clear All" filter to Invoices (#6776 #5156) @Abhijay007

### Bug fixes

* Fix connection failure with phoenixd on mainnet (https://github.com/btcpayserver/BTCPayServer.Lightning/pull/170) @armelinw
* PoS: Attempting to pay via Custom Amount in Product List mode would returns error 404. (#6786) @NicolasDorier
* PoS: When using the Keypad (with cart), the button to proceed to checkout wasn't enabled if all selected items in the cart were free. (#6785) @NicolasDorier
* PoS: When paying an item via Print View, the tax were not applied and receipt wasn't showing the item purchased. (#6788) @NicolasDorier
* PoS: When paying an item via Print View, the custom amount option wasn't working. (#6788) @NicolasDorier

## 2.1.4

### Bug fixes

* Fix keypad crash introduced by 2.1.3

## 2.1.3

### Bug fixes

* Free items in the PoS were generating top-up invoices rather than settled invoices (#6780) @NicolasDorier
* When a POS has a form, the amount adjusts incorrectly (#6782) @Kukks

## 2.1.2

### New features

* POS: Apply tax rates to items, show in checkout/receipts (#6724 #6712) @NicolasDorier
* POS: Improved total breakdown in receipts and cart (#6739) @NicolasDorier
* POS Report: Add tip and subtotal (#6749) @NicolasDorier
* New webhooks: InvoiceExpiredPaidPartial, InvoicePaidAfterExpiration (#5936 #6723) @rockstardev
* Added Coinmate rate provider, recommended for CZK (#6707 #6725) @d4rp4t
* Can RBF sweeping transactions (#6748) @NicolasDorier
* Admin can change default store templates (#6704) @NicolasDorier
* Store owners can configure fallback rate source (#6705) @NicolasDorier
* Greenfield: Include `amountPaid` on greenfield invoices (#6747 #2525) @TChukwuleta
* Phoenixd support (https://github.com/btcpayserver/BTCPayServer.Lightning/pull/169 https://github.com/btcpayserver/btcpayserver-docker/pull/987) @pm47 @armelinw

### Bug fixes

* Yadio rate lookup failure (#6743 #6729) @Abhijay007
* RBF label inconsistency on replacement txs (#6748) @NicolasDorier
* Crash when fee rate below minimum during RBF (#6748) @NicolasDorier

### Improvements

* Switched to textarea for full lightning connection string (#6706) @rockstardev
* POS Keypad: shows amount being input rather than total (#6739 #6768) @NicolasDorier

## 2.1.1

Note: If you installed the XPub Extractor plugin, you will need to update it.

### New features

* Add support for a subset of wallet policy output descriptors (BIP388, BIP389) @NicolasDorier
* Add support for hardware wallet taproot signing (BIP86) (#6678) @NicolasDorier
* Enables linking payment requests to external invoices (e.g., QuickBooks, Xero) via a `Reference Id`. (#6642) @rockstardev
* Allows searching Payment Requests `Reference Id`. (#6642) @rockstardev
* Introduces a webhook triggered when a Payment Request is fully paid, useful for automating emails or other actions. (#6642) @rockstardev

### Bug fixes

* In the Send dialog, scanning a QR code leaves the 'bitcoin:' prefix in the destination field. (#6693 #6665) @dennisreimann @sapakus
* In the Send dialog, the camera doesn't stop scanning after reading a QR code. (#6693) @dennisreimann
* In the Multisig Server setup, choosing the PSBT signing option unexpectedly returns to the transaction list. (#6668 #6690) @NicolasDorier
* Recreating an aborted TX in MultiSig on Server setup crashes (#6682 #6669) @NicolasDorier
* Managers could not manage payouts in the UI (#6679) @NicolasDorier
* Signing with seed with multisig wallet would not always recognize the seed (#6674 #6670) @NicolasDorier
* Remove potential 'Invalid chains' error at startup. @NicolasDorier
* Payment requests were uneditable after an invoice is received. (#6664) @NicolasDorier
* `{PaymentRequest.Amount}` in email template would not be properly replaced by its value. (#6666) @rockstardev
* In the Multisig Server setup, two simultaneous pending transaction could end up invalidating one another by spending the same UTXO. (#6699) @NicolasDorier

### Improvements

* Allow translation of the UI text in the hardware wallet pairing page (#6678) @NicolasDorier
* Remove the Confirm Addresses page during hardware wallet import, but force verification on device during the pairing process (#6678) @NicolasDorier
* After hardware wallet import, set the Label to the name of the model of the wallet. (#6678) @NicolasDorier
* Attempt to automatically detect if the hardware needs `Default Include NonWitness Utxo`. (#6678) @NicolasDorier
* When using multisig, include xpubs in the PSBT so wallets like Coldcard works without requiring prior xpub registration. (#6696) @NicolasDorier
* Do not ask passphrase to Trezor One if passphrase protection isn't enabled on it. (#6678) @NicolasDorier
* Add a confirmation prompt for the deletion of an Email Rule (#6675 #6662) @wbalbo
* Adds a convenient button to copy the public URL of a Payment Request. (#6642) @rockstardev
* Mobile devices now display a numeric keypad for number input on the Point of Sale page. (#6673) @iBobik

## 2.1.0

Breaking change: If you are using Monero or ZCash, you will need to install [their respective plugins](https://blog.btcpayserver.org./btcpay-server-2-1-0/#pluginizing-zcash-and-monero) after this update.
Note that if you aren't using the docker deployment, you will need to remove `--chains xmr` or `--chains zec` (or corresponding `BTCPAY_CHAINS`) from BTCPay Server configuration.

Please read [our blog post](https://blog.btcpayserver.org./btcpay-server-2-1-0/) for more details.

### New features

* Add better MultiSig flow when all users are using BTCPay Server @rockstardev
* Remove ZCash and Monero from core code (#6535) @NicolasDorier
* Disable cold wallet creation by default (#6626) @NicolasDorier
* Adding support for RBF and improve UX for CPFP (#6581) @NicolasDorier
* Greenfield: added `refundBOLT11Expiration` to Get/Update store endpoint (#6644) @NicolasDorier
* Greenfield: Added `invitationLink` and `disabled` properties to user APIs (#6649) @dennisreimann

### Bug fixes

* Translatable text with accents were improperly rendered (#6622 #6623) @dennisreimann
* Fix: Refunds through API were ignoring BOLT11 expiration at store level (#6644) @NicolasDorier
* Fix: PaymentRequests created via API never expires (#6657) @NicolasDorier

### Improvements

* Improve UX for store email rules triggers (#6629) @rockstardev
* Store users: Ensure the last owner cannot be downgraded (#6654) @dennisreimann

## 2.0.8

### Bug fixes

* Fix potential migration crash when upgrading from pre 2.0 @NicolasDorier

## 2.0.7

### New features

* Display fiat amount previews in Transaction Details page (#6610) @rockstardev
* Greenfield: Adding endpoint to set server email settings (#6601) @rockstardev

### Bug fixes

* JS-Modal is missing contact us link at end of invoice (#6614 #6615) @dennisreimann
* Forms: Properly support checkbox type (#6596 #6592) @dennisreimann
* Forms: Remove unsupported input types @dennisreimann
* Lightning Address: Display validation messages on failed creation (#6597 #6590) @dennisreimann
* Fix: Display unconfirmed transactions with lower opacity (#6600) @dennisreimann
* Greenfield: Wallet's transaction had null blockhash on greenfield @NicolasDorier
* Invalid currency pair (FARTCOIN_USDC) may show in the logs when using kraken rate provider (#6577) @NicolasDorier

### Improvements

* Fix: Archived invoices shouldn't be browsable by non authenticated users  (#6588) @ThiagoOyo
* UI: Fix spacing of Lightning Address info on invoice details page @dennisreimann
* Dashboard: Remove store name headline (#6598) @dennisreimann
* If an On-Chain payment get replaced, log it in invoice logs rather than console (#6595) @NicolasDorier
* Remove LNURL description hash check (#6580) @reneaaron

## 2.0.6

This release contains a security fix for merchants using refunds/pull payments On-Chain with automated payout processors. Please update as soon as possible.
We could not reproduce the reported issue on our own instances, but the reporting merchant confirmed the issue was resolved.

### New features

* SEO: Add ability to customize HTML meta tags and HTML lang attribute for crowdfund and PoS (#6229) @Nisaba
* Add the ability for merchants to manually transition a payout from the `InProgress` state to `AwaitingPayment`. (#6564) @NicolasDorier

### Bug fixes

* **Security fix**: Critical fix to prevent duplicate payouts in certain On-Chain configurations. (#6540 #6564) @NicolasDorier
* Store: Allow resetting custom email server (#6547 #6546) @dennisreimann
* UI: Fix store's custom CSS URL (#6555 #6554) @dennisreimann
* Fix: Sidemenu unscrollable on Firefox for Android (#6548 #6552) @dennisreimann
* Fix: Migration bug from V1 to V2 which can happen on very old instances (#6551) @NicolasDorier
* Fix: Migration bug from V1 to V2 for users which used the old ETH integration (#6539) @NicolasDorier
* Fix: The route `GET v1/stores/{storeId}/payment-methods/{paymentMethod}` was returning a wrong `enabled` property if `onlyEnabled` query parameter was passed. (#6570) @NicolasDorier
* Fix: The route `PUT v1/stores/{storeId}/payment-methods/{paymentMethod}` for on-chain payment method was not supporting the documented config payload. (#6570) @NicolasDorier
* Dashboard: Fix Lightning balance display for tiny amounts (#6573) @dennisreimann

### Improvements

* Add a warning about our Shopify integration being [deprecated by Shopify](https://changelog.shopify.com/posts/shopify-scripts-deprecation). Add link to our new plugin for it. (#6559) @TChukwuleta
* Relaxing some payjoin related rules in accordance with changes to the BIP78 spec (#6561) @NicolasDorier
* Add kraken as default rate provider for CAD @NicolasDorier
* Add tooltip and link to pull-payment tags in wallet's transaction list (#6562) @NicolasDorier
* Make Checkout Cheat Mode extensible by plugins (#6543) @NicolasDorier
* Allow receipt to be shown in iframe (#6574) @dennisreimann
* if the checkout page is shown within an iframe and hides the back to store link (#6574) @dennisreimann

## 2.0.5

### Bug fixes

* Invoices: Allow admin to see users' invoices (#6517) @dennisreimann
* UI: Fix inconsistent responsiveness of labels (#6508, #6501) @dennisreimann
* Greenfield: Receipt options from the GetInvoice route were not reflecting the store's settings (#6483) @dennisreimann
* Checkout: Fix regression affecting the UI of the SideShift, FixedFloat, and Trocador plugins (#6481) @dennisreimann
* Fix several incorrectly generated links when `BTCPAY_ROOTPATH` is used (#6506)

### Improvements

* Checkout: Add support link to footer (#6511, #6495) @dennisreimann
* Pull Payment: Add "Copy Link" button to the action column (#6516, #6515) @dennisreimann
* Greenfield: Remove authorization requirement for PoS data (#6499) @dennisreimann
* Greenfield: Resolve store user's image URL @dennisreimann

### Feature removed

* Remove the Lightning Balance histogram from the dashboard (too slow on large instances).

## 2.0.4

### New features

* Add QR Code with link to invitation email (#6438) @dennisreimann
* Add rate providers for Norwegian exchanges (Bitmynt and Bare Bitcoin) (#6452) @schjonhaug
* Greenfield: Improve store users API (#6427) @dennisreimann
  * Adds an endpoint to update store users (before they had to be removed and re-added)
  * Checks for the existence of a user and responds with 404 in that case (fixes #6423)
  * Allows retrieval of user by user id or email for add and update (consistent with the other endpoints)
  * Improves the API docs for the store users endpoint
  * Adds details to store user data

### Bug fixes

* Fix: correct `  <` plugin dependency implementation (#6420) @jackstar12
* Fix: Point of Sale as PWA on iOS no longer working in Lockdown mode (#6422 #6424) @leesalminen
* Greenfield: Users API fixes (#6425) @dennisreimann
  * Do not crash when creating users without a password
  * More precise error message for user approval toggling
* App: Sales stats should only include paid invoices (#6444) @dennisreimann
* Fix: Combination of status filters on invoices page causes 500 fatal server error (#6437) @NicolasDorier
* Fix: Payment Requests should show payments of invalid invoices (#6412) @NicolasDorier
* Bugfix: Providing updated PSBT with QR Code was not possible (#6459 #6460) @Orcinus21

### Improvements

* UI: Move App's invoices link to the top (#6429) @dennisreimann
* Account: Sign in users after accepting an invitation or resetting a password (#6442) @dennisreimann
* Improve display for the PoS editor (#6441 #6436) @dennisreimann
* Fix: Truncate center CSS for icons (#6465) @jackstar12
* Do not throttle authenticated users on a PoS application (#6415) @Kukks
* Plugin: Add `IGlobalCheckoutModelExtension` to allow a plugin to customize checkout experience regardless of the payment method (#6470) @NicolasDorier
* Plugin: Add `IExtendedLightningClient` to allow a plugin to better validate a lightning connection string, and customize display stringss. (#6467) @NicolasDorier

## 2.0.3

If you are using Boltcards, we advise you to update to this release.

### New features

* Greenfield: Histograms: Add Lightning data and API endpoints (#6217) @dennisreimann
* Greenfield: Add image upload for app items (#6226 #6075) @dennisreimann

### Bug fixes

* Fix: Getting notifications via API would crash @NicolasDorier
* Boltcard would get bricked during reset from the balance view with wrong card (#6400) @NicolasDorier
* UI: Fix escaped HTML tags in UTXO rescan message (#6399 #6398) @dennisreimann
* UI: Allow text break in labels to avoid horizontal scrolling (#6366) @dennisreimann
* UI: Fix missing navigation links for store managers (#6368) @dennisreimann
* Fix: Incorrect calculation for crowdfund and payment request status (#6381 #6371) @NicolasDorier
* Fix: Pay button shouldn't throw exception if currency isn't specific (#6324 #6395) @NicolasDorier
* UI: Do not escape apostrophe in custom server name (#6391 #6352) @dennisreimann
* UI: Fix close icon in create store wizard @dennisreimann
* Fix: Pull payment could get stuck in Pending mode (#6259 #6394) @NicolasDorier
* Fix: Activating the automated payout processor in the UI would crash @NicolasDorier
* Fix: Newline during import of multisig xpub results in different addresses for wallet (#6328 #6386) @NicolasDorier
* Fix: WalletCamera for Address scanning doesn't work (#6373 #6370) @dennisreimann
* Fix: InvoiceCurrencyAmount and Rate columns in reports displays 0.00 (#6385 #6364 #6384) @NicolasDorier
* Fix: center qr code (#6362 #6361) @jackstar12
* Fix: Do not automatically retry of payouts if they are non interactive (Boltcard) (#6382 #6377) @NicolasDorier
* Fix: The lightning symbol was missing in the payment stats (#6376) @NicolasDorier
* Store: Fix missing invitation email when adding new user (#6372 #6369) @dennisreimann

### Improvements

* Greenfield: Create payoutMethods is now optional for creating a pull payment (#6396 #6147) @NicolasDorier
* POS: Update button icons (#6390) @dennisreimann
* Improve error messages for on-chain related greenfield operations (#6393 #6261 #6248) @NicolasDorier
* Docs: Improve invoice paymentTolerance API docs (#6383 #6378) @dennisreimann
* Add an additional Lightning implementation-specific error message if a payout payment fails due to no route found @NicolasDorier
* UI: Improve brand color adjustment (#6351) @dennisreimann

## 2.0.2

If you are using the Nostr or Blink plugin, consider this release **security-critical**.

Without it, an attacker with access to a pull payment could drain the Lightning wallet without limit.

### Bug fixes

* Fix: Payouts were incorrectly marked as canceled even after successful completion (#6365) @NicolasDorier
* Fix: Unable to export csv/xml from Reports (#6356 #6357) @dennisreimann

## 2.0.1

### Bug fixes

* Fix: Wrong manifest downloaded when installing plugin on old btcpay (Ported on 1.13.x) (#6354, #6344)
* Resolve pull payment timezone (#6348) @TChukwuleta
* Fix: Payouts with unknown state should be considered pending @jackstar12
* Fix: Crowdfund page was crashing from 2.0.0 (#6347, #6342, #6346)

## 2.0.0

BTCPay Server 2.0 contains a lot of new features, but also breaking changes.
Please refer to our blog post before upgrading — here are the most noteworthy things:

* Large instances may experience a few minutes of database migration
* Custom integrations and plugins need to get updated as well to ensure compatibility with our 2.0 API
* Developers leveraging the Greenfield API should check our breaking changes to ensure 2.0 compatibility

### New feature

* Interface localization (#5662 #6118 #6119 #6120 #6203 #6271 #6292 #6302 #6318) @NicolasDorier @dennisreimann
* New sidebar navigation (#5744 #6267)  @dstrukt @dennisreimann
* Improved onboarding flow (#6188 #6231 #6233)  @dstrukt @dennisreimann @pavlenex
* Improved branding options (#5947 #5992) @dennisreimann @dstrukt
* Support pluginable rate providers (#5777) @Kukks
* User: Add name and profile picture (#6008) @dennisreimann @NicolasDorier
* Greenfield: Manage notifications (#6058) @dennisreimann
* Greenfield: Add file endpoints and upload (#6075) @dennisreimann

### Bug fixes

* Greenfield: Fix payment method update regression (#5932) @dennisreimann
* Allow to use a different Postgres schema (#5901) @NicolasDorier
* Checkout: Minor fixes and improvements (#5962 #6181 #6297) @dennisreimann @NicolasDorier
* Fix connecting to websockets without reverse proxy (#5981) @NicolasDorier
* Allow user to input a passphrase for Trezor v1 (#5980) @NicolasDorier
* Fix taproot PSBT parsing and show better error message (#5993) @NicolasDorier
* Invoice refund fixes (#6086) @NicolasDorier
* Lightning: Incorrect rounding of amounts (#6201 #6202) @NicolasDorier
* Lightning: Fix lightning payment status check (#6219) @jackstar12
* POS: Fix accounting for manually entered keypad amounts (#6178) @dennisreimann
* XMR: Fix status message (#6111) @napoly
* Fix Monero and ZCash not tracking addresses @NicolasDorier
* Move wallet payment settings back to store settings (#6251) @dennisreimann
* Dashboard: Fix app stats sorting (#6265) @dennisreimann

### Improvements

* The Big Cleanup: Refactor BTCPay internals (#5809 #5900 #5944 #5974 #5982 #6152 #6153 #6197 #6198 #6215 #6243 #6304 #6314) @NicolasDorier
* Database and Migration cleanups (#5905 #5904 #5939 #5937 #5971 #5989 #6170 #6173 #6207 #6232 #6240 #6244 #6260) @NicolasDorier
* Show Lightning node availability in navigation (#5951) @dennisreimann @NicolasDorier
* Deployment: Guard against running current master (#5959) @Kukks
* Pull Payments: Show better error message for invalid destination (#5969) @NicolasDorier
* Payout: Add topups to payouts (#6187) @NicolasDorier
* Payout: Automated processors get disabled after repeated failures (#6320) @NicolasDorier
* Receipt: Cut lightning payment so receipt takes less space @rockstardev
* Recommended exchange to be resolved during invoice creation (#5976) @NicolasDorier
* Design system and icon updates for 2.0 (#5938) @dstrukt @dennisreimann
* POS: UI improvements (#6009 #6055 #6088 #6172) @dennisreimann @TChukwuleta
* POS: Validate IDs when parsing items template (#6228) @dennisreimann
* POS: Option for user sign in via the QR code (#6231) @dennisreimann
* Shopify: Refactor logic (#6029) @Kukks
* BTCPayServerClient refactoring (#6024) @dennisreimann
* Greenfield: API clarifications @ndeet
* Greenfield: Uniformize Wallet API's path (#6209) @NicolasDorier
* Greenfield: Refactor app endpoints (#6051) @dennisreimann
* Greenfield: Add store id for notifications (#6093) @dennisreimann
* Greenfield: App endpoints for sales statistics (#6103) @dennisreimann
* Greenfield: Set the label when generating a wallet for store (#6186) @NicolasDorier
* Greenfield: Renaming of various properties in the Payouts API (#6246) @NicolasDorier
* Greenfield: Select default payoutMethodId if none are selected in the refund route (#6315) @NicolasDorier
* Notifications: Improved List View (#6050 #6169) @TChukwuleta
* Shopify: Create invoice when the payment page opens (#6109) @NicolasDorier
* Dashboard: Include hover to display total sales per day (#6174)
* Invoice: Improve zero amount invoice handling (#6199) @dennisreimann
* Wallet: Improve TX ID display (#6190) @dennisreimann
* Wallet: Generate receive address automatically (#6122) @dennisreimann
* Wallet: UI improvemnts (#5851) @dennisreimann
* Make Role Permissions more human legible (#6191) @dennisreimann
* Handle password reset when SMTP isn't configured or validated (#6150) @TChukwuleta
* Prevent app creation without wallet creation (#6255) @TChukwuleta
* Crowdfund: Add image upload support (#6254) @TChukwuleta
* Optimize load time of StoreRoles related pages/routes (#6245) @NicolasDorier
* Plugins: Make development of plugins easier (#6270) @NicolasDorier
* Plugins: Support for searching plugins by name @rockstardev
* Plugins: Disable plugins crashing at startup (#6290) @NicolasDorier
* Plugins: Improve UX for uninstalling disabled plugins (#6291) @NicolasDorier
* Plugins: Provide store info to modify-lnurlp-request filter (#6312) @jackstar12
* Checkout: Show warnings if NFC payment isn't complete (#6288) @NicolasDorier
* Checkout: Make `BitcoinCheckoutModelExtension` support other payment handlers (#6311) @jackstar12
* UI: Paging improvements (#6332) @dennisreimann
* UI: Add download button to logs view (#6330) @jackstar12
* Boltcard: Require non interactivity for payments (#6289) @NicolasDorier
* LND: Upgrade to 0.18.3-beta (#6303) @rockstardev
* Core Lightning: Upgrade to 24.08.2 (#6323) @NicolasDorier

## Deprecations

* Remove experimental custodian accounts feature (#5863 #6193) @Kukks
* Remove Checkout V1 (#5906) @NicolasDorier
* Remove MySQL and SQlite dependencies (#5910) @NicolasDorier
* Remove period concept from PullPayment (#5963) @NicolasDorier
* Remove the Altcoins build (#6177) @NicolasDorier
* Dashboard: Remove View All link for Top Items (#6072) @dennisreimann

## 1.13.7

If you are using Boltcards, we advise you to update to this release.

### Bug fixes

* Boltcard would get bricked during reset from the balance view with wrong card (#6400) @NicolasDorier
* Fix: Newline during import of multisig xpub results in different addresses for wallet (#6328 #6386) @NicolasDorier
* Fix: Pay button shouldn't throw exception if currency isn't specific (#6324 #6395) @NicolasDorier
* UI: Allow text break in labels to avoid horizontal scrolling (#6366) @dennisreimann

## 1.13.6

* Fix: Wrong manifest downloaded when installing plugin on old btcpay (Ported on 1.13.x) (#6354, #6344)

## 1.13.5

### Bug fixes

* Fix: Plugin Exception Handler didn't disabled plugin if crash was detected @NicolasDorier
* Fix: Kraken rate provider failing due to bid > ask @NicolasDorier

## 1.13.4

### Bug fixes

* LNUrl payouts failing due to amount restriction wouldn't be immediately canceled (#6061) @Kukks
* Fix row ordering and display issues in reporting (#6065 #6087, 597e2b0e) @NicolasDorier @dennisreimann
* Parse Timespan strings in the API properly (#6012) @dennisreimann
* "Return to Store" link in the invoice receipt should return to the redirectUrl (#6079) @dennisreimann
* Fix crash caused by custom explorer links in some conditions (#6077 #6078) @dennisreimann
* Fix: Can't save email settings on store level (#6076 #6080) @dennisreimann
* Reports: Fix dropdown z-index @dennisreimann
* Shopify: Properly cancel an order when BTCPay invoice expires and restock the inventory (#6104 #6107 #6108) @NicolasDorier
* Shopify: Generate BTCPay invoice as soon as the payment page in shopify opens (#6105) @NicolasDorier

### Improvements

* Checkout: Display item description if present (#6082) @dennisreimann
* Disable plugins if they crash the Dashboard page (#6099) @NicolasDorier
* Hide empty values in the receipts (#6079) @dennisreimann
* Greenfield: Add the invoice metadata of a Lightning Address (#6067 #6084) @dennisreimann

## 1.13.3

### Bug fixes

* Fix a potential crash on the receipt print page (#6045) @dennisreimann
* Fix invoice paid for topping up a pull payment didn't top up. @NicolasDorier
* Pull payment: Enable CORS for LNURL request (#6044) @dennisreimann

## 1.13.2

### New features

* Add refund reports (#5791) @NicolasDorier
* Allow `lightning:` in html hyperlinks (#6002 #6001) @dennisreimann

### Bug fixes

* If you specified a 0 amount bolt 11 invoice for a payout, it would be incorrectly validated and not accepted. (#5943 #5819) @Kukks
* Domain mapping constraint: Fix .onion case (#5948 #5917) @dennisreimann
* Pull payment QR scan fixes (#5950) @dennisreimann
* Server email settings: Fix missing password field (#5952 #5949) @dennisreimann
* Fix: Some valid taproot PSBT couldn't parsed and show better error message (#5715 #5993) @NicolasDorier
* Fix: Adding a label to a base58 addresses in the `Send Wallet` screen wasn't working (#6011) @NicolasDorier
* Fix: When an invoice expires, the corresponding Shopify order remains pending instead of canceling (#6021 #6027) @Kukks

### Improvements

* Search: Display text filters in search input (#5986 #5984) @dennisreimann
* POS: Allow overpay for articles with minimum price (#5997 #5995) @dennisreimann
* Improve data display on receipt (#5896 #5882) @dennisreimann
* Greenfield API clarifications (#5955) @ndeet
* Improvements to receipts display for PoS @rockstardev
* Fix layout on mobile on the dashboard (#5721 #6006) @dennisreimann

## 1.13.1

### Bug fixes

* Fix: CSV exports from the Reports were exporting dates in 12-hour format instead of 24-hour format. (#5915, #5922) @TChukwuleta
* Fix: Crash when configuring BTCPay Server with a non-default Postgres schema (Fix #5901) @NicolasDorier
* Fix: A payment request with an amount of 0 no longer causes the payment request's page to crash (#5926) @Kukks

### Improvements

* Prevent unintentional double payouts (#5931, #5913) @dennisreimann
* The `buyerEmail` field in a Payment Request's form will now set the email for the payment request (#5926) @Kukks
* Added Tether as a supporter to the BTCPay Server Foundation (#5891) @rockstardev

## 1.13.0

### New feature

* Server Settings: Customize instance name and add contact URL (#5718 #5872) @dennisreimann
* Admin overview of the stores on the instance (#5745 #5782) @dennisreimann @Kukks
* Onboarding: Invite new users (#5714 #5719 #5874) @dennisreimann @dstrukt
* POS: Add item list to keypad (#5814 #5857 #5877) @dennisreimann @dstrukt
* Wallet: Support BBQr PSBTSs (#5852) @Kukks

### Improvements

* Dashboard: Tooltip for balance on a particular day (#5650) @dennisreimann
* Shopify: Improve instruction display (#5752) @dennisreimann
* Wallet: Support 16mb PSBTs (#5768) @Kukks
* Invoice: Improve events display (#5775) @dennisreimann
* Crowdfund: Add forms (like with the POS) (#5659) @Nisaba
* API docs: Adding introduction, Authentication and Usage examples sections (#5772 #5858) @ndeet
* Policies: Cleanup and improvements (#5731) @dennisreimann @dstrukt
* Add legacy report (#5740) @Kukks
* Store: Move support URL to Checkout Appearance and improve wording (#5717) @dennisreimann
* Apps: Allow `mailto:` links in descriptions (#5736) @dennisreimann
* Webhooks: Fixes and docs (#5686) @Kukks
* UI: Deprecate the custom CSS options — use store branding (#5735) @dennisreimann
* Wallet: Reposition the camera scan icon on send page (#5790) @TChukwuleta
* Branding: Remove restriction of square dimension for store logo (#5738) @dennisreimann
* Apps: Make app name the default title (#5779) @dennisreimann
* Wallet: Label filter dropdown (#5802) @dennisreimann
* POS: App to show QR code for public page for easy setup (#5825) @TChukwuleta
* Payouts: Parallel payout for Lightning invoices (#5781) @Kukks
* Pull Payments: When opened in mobile, use deeplink to setup card (#5613) @NicolasDorier
* UI consistency: Use toggles in various setting views (#5769) @TChukwuleta
* Wallet: Improve info message (#5756) @rockstardev
* Item Editor: Apply item changes directly (#5849 #5871) @dennisreimann
* Specify mailto: prefix for emails in Server Settings (#5844) @TChukwuleta @dennisreimann
* UI: Improve Create First Store view (#5854) @dennisreimann
* Receipts: Smaller printed receipts (#5856) @Kukks

### Bug fixes

* Lightning: Closing Balance in Dashboard was showing incorrect value (#5716) @NicolasDorier
* Currencies: Remove decimals for Colombian (COP) and Argentina's Peso (ARS) (#5710) @TChukwuleta
* Wallet: Labels wouldn't be properly applied to some wallet's transactions (#5770) @NicolasDorier
* Apps: Don't redirect .onion requests to canonical domain (#5776) @dennisreimann
* UI: Make store selector list scrollable if necessary (#5760) @dennisreimann @dstrukt
* Lightning: Replace user info in server URL when logging (#5750) @dennisreimann
* Lightning: Setup page fixes (#5796) @dennisreimann
* Currencies: Fix currency-api link (#5803) @fawazahmed0
* Reports: Fix old payments not showing up in reports (#5812) @NicolasDorier
* POS: Fix exception when asking for data with a top up item (#5816) @dennisreimann
* Plugins: Do not have report name conflict with old plugin (#5826) @Kukks
* Lightning: Do not throw when local node is not synced and using external ln node (#5859) @Kukks

## 1.12.5

### Bug fixes

* Fix: Emergency fix for stores using Kraken rate source @NicolasDorier

## 1.12.4

### Bug fixes

* Fix: When the mempool fee was above 850 sat/vbyte, it was being rounded to 2000 sat/vbyte (#5643) @Kukks
* Fix: Bitpay's API rate route was not backward compatible for some queries (#5671) @NicolasDorier
* Fix: Partial Payment displayed 'Could not update BTC (LNURL-Pay)' in invoice logs (#5670) @NicolasDorier
* Fix: BTCPay Server failed to start the first time when installing a new plugin (#5595) @NicolasDorier
* Importing a Taproot account from Passport failed with no error message (#5518 #5638) @Kukks
* Fix: POS order with invalid form input was unable to reach the payment page (#5655 #5658) @dennisreimann
* Fix: Checkout v1 was not applying the custom style (#5628 #5615 #5616) @dennisreimann
* Fix: Test email with multiple recipients was crashing (#5649 #5648) @dennisreimann
* Fix: Test webhook for payment requests (#5680) @Kukks
* Fix: Sometimes importing a wallet file from Electrum would fail @NicolasDorier
* Fix: Creating a Store as a Guest generates a 403 error (#5688 #5689) @dennisreimann
* Fix: In Wallet Send, label were not applied to transactions (#5700) @NicolasDorier
* Fix: "View recent invoices" in Keypad PoS should be accessible for authenticated Guest users (#5702 #5698) @dennisreimann

### Improvements

* Checkout v2: Update checkout v2 translations from Transifex and ChatGPT (#5679) @NicolasDorier
* Checkout v2: Clicking the QR code now copies the full payment URI (#5625 #5627) @dennisreimann
* Improved checkout page load time by fetching the recommended fee in the background periodically (#5672) @NicolasDorier
* Clear any previous pending actions of a plugin when you click uninstall (#5577) @Kukks
* Display the plugin version that was disabled (#5577) @Kukks
* Show an update button on disabled plugins instead of an install button (#5577) @Kukks
* If a plugin is scheduled to be installed/updated, it will display which version was scheduled for the update. If a newer version is available than the scheduled one, an option to switch will be shown (#5577) @Kukks
* Improved fee rate approximation by linear interpolation between known block targets (#5643) @Kukks
* Prevented creation of payment requests when a wallet is not set up (#5620) @TChukwuleta
* Hide LN Balance when using an internal node and not a server admin (#5639) @Kukks
* Added a link to the Greenfield API Key management page from the store's settings Access token page (#5635) @hiluan
* Removed the 'What's New' button and information (#5608 #5618) @hiluan

## 1.12.3

### Bug fixes

* Fix: Crashes would happen on some plugins introducing new apps type (#5590) @dennisreimann

## 1.12.2

### Bug fixes

*  Plugins: Fix missing uninstall button (#5587) @dennisreimann
*  Webhooks: Fix invoice interpolation (#5586 #5584) @dennisreimann

## 1.12.1

Recommended update for users using Boltcard with pull payments or Top-Up invoices.

Breaking change: Boltcards linked to pull payments in version 1.12.0 are not compatible with version 1.12.1.

# New Features

* A disabled plugin can now be uninstalled in the UI (#5570) @Kukks

### Bug fixes

* Fix: Payments to Top-Up could go undetected due to a race condition (#5568) @NicolasDorier
* Lightning: Fixed the connection display name in LN settings (#5569) @dennisreimann
* Prevent redirection to archived store after login (#5566) @dennisreimann
* Use PullPaymentId to derive the cardkey of a Boltcard (#5575) @NicolasDorier
* Greenfield: The Link a boltcard to a pull payment route would not generate new keys for the boltcard when onExisting was set to UpdateVersion. @NicolasDorier

### Improvements

* Lightning Address: Use lowercase usernames when resolving (#5579) @dennisreimann
* UI: Form validation summary now matches alert style (#5576, #5564) @dennisreimann
* Improved error message in Vault if a hardware device isn't supported @NicolasDorier
* Lightning: Allow LND to be used with non-admin macaroons (#5567) @dennisreimann
* Fix in API Documentation: The Link a boltcard to a pull payment had incorrectly documented permissions. @NicolasDorier

## 1.12.0

### Noteworthy

* With this release we upgrade to .NET 8, which also requires a current version of the Docker engine (>= 20.10.10).
  We will try to migrate outdated versions when upgrading BTCPay Server, but if you see these [symptoms](https://docs.linuxserver.io/FAQ/#symptoms) after updating, please [upgrade Docker engine manually](https://docs.docker.com/engine/install/).
* We changed a lot of things under the hood, making the Lightning integrations extendible by plugins and also preparing the
  migration of Altcoins to plugins. If you are using plugins, you will most likely find them disabled after this update, because
  new versions compatible with BTCPay Server v1.12 are required. Please see the "Manage Plugins" section once updated.
* We are ending support for Postgresql 11 as it reached 5 years after its initial release. Read more about [end-of-life (EOL) of postgresql](https://www.postgresql.org/support/versioning/). While Postgresql 11 should still work with BTCPay Server, we will not keep compatibility moving forward.

### New feature

* Webhooks: Support for Payment Requests, Payouts and extendibility by plugins (#5421) @Kukks
* Support BIP129 Multisig wallet import (#5389) @Kukks
* POS Keypad: Add plus and change clear functionality (#5396) @dennisreimann @dstrukt
* Forms: Support adjusting invoice amount by multiplier, enables percentage-based discount codes (#5463) @Kukks
* Can pair or reset a Boltcard to a pull payment (#5419) @NicolasDorier
* Plugins: Allow scheduling installs/updates of future plugins (#5537) @Kukks

### Bug fixes

* Webhooks: Re-add OverPaid property to WebhookInvoiceSettledEvent (#5538 #5496) @dennisreimann
* Apps: Filter list lookups by available app types (#5482) @dennisreimann
* Wallet: Use application/jsonl as MIME type for BIP329 label export (#5489) @dennisreimann
* Wallet: Fill label from BIP21 (#5428) @dennisreimann
* Greenfield: LNURLPay store payment method fixes (#5446) @dennisreimann
* Greenfield: Fix invoice refund permission (#5558) @Kukks
* Do not activate Blazor in Wizard screens (#5435) @NicolasDorier
* Pull Payment: Display the amount of claims (#5427) @NicolasDorier
* Dashboard: LND limbo balance had the wrong unit (a 1 BTC limbo balance would show as 0.001 BTC) @NicolasDorier
* Fix occasional concurrency issue which would result in app settings change not being properly saved (#5565) @NicolasDorier

### Improvements

* Upgrade to .NET 8.0 (#5479) @NicolasDorier
* Enhance fine grain permissions (#5502) @Kukks
* Checkout: NFC improvements (#5509) @dennisreimann
* Checkout: Receipt improvements (#5505) @rockstardev @dennisreimann
* Payment Request: Improve public view (#5413) @dennisreimann @dstrukt
* POS Keypad: List recent transactions (#5478) @dennisreimann @dstrukt
* POS Cart: Add options for search and categories display (#5438) @dennisreimann
* POS Cart: Horizontal scrollable filters (#5391) @dennisreimann
* POS and Crowdfund: Item editor improvements (#5418 #5449) @dennisreimann
* Reporting: UI improvements (#5432) @dennisreimann @dstrukt
* Wallet: Use Mempool.space fee estimation (#5490 #5556) @Kukks @NicolasDorier
* Wallet: Update Passport instructions for import (#5423) @sethforprivacy
* Plugins: Send notification when a new plugin version is available (#5450) @Kukks
* Plugins: Improve crash detection on startup and hint at disabled plugins (#5514) @dennisreimann
* Plugins: Add disclaimer (#5552) @dennisreimann
* Server Policies: Add warnings for certain options (#5554) @dennisreimann
* Greenfield: Remove unused checkout type setting from POS (#5512) @dennisreimann
* Greenfield: Make checkout type V2 default for new stores (#5495) @dennisreimann
* Domain mapping: Redirect root app to canonical URL (#5471) @dennisreimann
* Lightning: Make implementations extendible by plugins (#5422) @Kukks
* Lightning: Upgrade LND to 0.17.2-beta @rockstardev
* Store Branding: Use store logo as favicon (#5519) @dennisreimann
* Rate Providers: Remove Bittrex (#5553) @Kukks
* UI: Unify list views (#5399) @dennisreimann @dstrukt
* UI: Unify public page styles (#5460 #5462 #5466) @dennisreimann @dstrukt
* UI: Add system option for theme switch (#5473) @dennisreimann
* UI: Pull payment improvements (#5453) @dennisreimann
* UI: Switch pos data to metadata in invoice create view (#5412) @Kukks
* UI: Improve invoice's webhooks table (#5545) @NicolasDorier
* UI: Remove forced center alignment for POS description (#5555) @dennisreimann

## 1.11.7

### New feature

* Pull Payment: Add QR scanner for destination and infer payment method (#5358) @dennisreimann
* Greenfield: Allow deleting user by email (#5372) @Kukks
* Greenfield: Add missing checkout (V2) settings (#5406, #5403) @dennisreimann

### Bug fixes

* The payments report wasn't properly accounting for Liquid assets and some altcoins (#5388 #5371) @Kukks
* Switching currencies in the checkout page may have inversed `Amount Due` and `Recommended Fee` (#5390) @dennisreimann
* Reporting now properly formats decimals (#5363) @dennisreimann
* API docs: Fix several errors and warnings (#5380) @ai-oleynikov
* Fix Poloniex and Ripio rate provider (#5365) @Kukks
* Removed unused Argoneum and Exchangerate.host rate provider (#5365) @Kukks
* Fix: If a store was accepting USDt, invoices wouldn't be processed properly. @Kukks
* Email rules, Recipients required even if "send mail to buyer" (#5345 #5357) @dennisreimann
* Fix: BTCPayServer.HostedServices.BitpayIPNSender fail to send notifications on some locale (Fix #5361) @AdilElFarissi

### Improvements

* Invoice: Improve payment details page (#5362) @dennisreimann
* Crowdfund: Improve no perks case (#5378 #5376) @dennisreimann
* Switched recommended exchanges for COP and UGX to yadio @Kukks
* Forms: Make zip code a required field in predefined address form (#5405) @dennisreimann
* Adjust swagger doc to latest change in Greenfield API @ndeet

## 1.11.6

An update is recommended if you share your server with many users. Your server could crash (Error HTTP 500) if you have a high number of users.

### Bug fixes

* Fix: After a while, a busy server would send error HTTP 500 (#5354) @NicolasDorier
* Fix: Exchangerate.host falsly appear as Yadio in the UI (#5347) @NicolasDorier

### Improvements

* Improve receipt info display (#5350) @dennisreimann
* Recommend Yadio for ARS currency rate (#5347) @NicolasDorier
* Recommend exchangeratehost for COP currency rate @NicolasDorier
* Hide 'Connection established' when connection to server come back (#5352) @NicolasDorier

## 1.11.5

### New feature

* Reporting: Add payouts (#5320) @Kukks
* Wallet: Delete custom labels (#5324, #5237) @dennisreimann
* Dashboard: Show revenue data for keypad (#5317) @dennisreimann
* Dashboard: Show the number of paid invoices in the last 7 days (#5316, #5300) @dennisreimann
* Login: Add Remember Me button (#5307, #5302) @dennisreimann
* Archive stores and apps (#5296) @dennisreimann
* New permission: Can archive pull payment (#5274) @Kukks
* Pull Payment: Show QR code for LNURL-Withdraw (#5274) @Kukks

### Bug fixes

* Fix: Transient error 500 when accessing the wallet page (#5326, #5328) @NicolasDorier
* Fix: Revert to default block explorer button wasn't working (#5340) @NicolasDorier
* Payment Request: Reflect processing status for on-chain payments (#5309, #5297) @dennisreimann
* NFC: Fix error display (#5305) @dennisreimann

### Improvements

* Email Rules: Add default texts and document placeholders (#5314) @dennisreimann
* UI: The on-chain addresses should only be truncated on the middle (#5313, #5311) @dennisreimann
* Store settings: Allow configuring NFC permission beforehand (#5319) @Kukks
* Remove legacy export (#5293) @NicolasDorier

## 1.11.4

Minor update recommended for deployment stacks which were using MySQL/SQLite backend in the past such as Raspiblitz, Umbrel, Embassy OS.

We fix a migration to postgres error that has been introduced a few versions ago.

### New feature

* Display wallet balance in default currency in the on-chain wallet navigation (#5281) @vbouzon

### Bug fixes

* Fix: Error on the MigrationStartupTask (#5233) @NicolasDorier
* Fix: The "Open in wallet" button in the checkout page was not working properly on some browsers (#5284) @dennisreimann

## 1.11.3

### Bug fixes

* Fix LNDHub connection strings parsing @Kukks
* Paying through LNDHub with an explicit amount wouldn't send the right amount @Kukks
* The `Open with wallet` deep link in the checkout page wasn't working properly on some browsers.
* POS: Fix alignment of items in static view (#5271) @dennisreimann
* Only show LNAddress section if the user has the permission @Kukks
* Fix crash on /wallets/transactions with non zero skip parameter (#5183) @NicolasDorier
* Do not block payments on LN while syncing if it is not internal node (#5269) @Kukks
* Fix LN payout manual payments UI crashing when payouts are not tied to pull payment

### Improvements

* If the PoSData property is a stringified JSON, presents it nicely in invoice details (#5275) @dennisreimann
* POS: Unify item display in editor (#5266 #5272) @dennisreimann
* remove store ID from view request url (#5256) @dstrukt

## 1.11.2

## Bug fixes

* Language Select box cut off on checkout (#5210) @evanc-ole
* POS: Multiple fixes (#5228 #5241 #5252) @dennisreimann
* Greenfield: Fix invoice lookup by capitalized status (#5245) @dennisreimann
* Fix temporary file downloads for local storage option @Kukks

### Improvements

* POS: Handle flexible price items in cart view (#5238) @dennisreimann
* POS: Combine search term and category selector (#5241) @dennisreimann
* Email Rules: Improve validation (#5234) @dennisreimann
* Receipt improvements (#5239) @dennisreimann
* Improve invoices status filter (#5248 #5251) @dennisreimann

## 1.11.1

## Bug fixes

* Language Select box cut off on checkout (#5210) @dstrukt
* POS Cart view malformed when special characters are in items (#5203 #5211) @Kukks
* Errors creating invoice from public form were not shown in the UI (#5208 #5211) @Kukks
* Cart view doesn't show item when the amount field is custom (#5204 #5211) @Kukks
* Can't save the item when adding a new category in POS (#5205 #5211) @Kukks

## 1.11.0

### New Features

* Complete overhaul of Invoice Reporting (#5095 #5155) @NicolasDorier
* POS Cart redesign (#5109 #5171) @dennisreimann @dstrukt
* Add product categories to POS apps (#5088 #5078) @NicolasDorier
* Checkout v2: Play sound when invoice is paid (#5085 #5113) @dennisreimann @webwworthy
* Add support for ExchangeRateHost and FreeCurrencyRates rate providers (#5166) @Kukks


### Bug fixes

* Support NFC on modal (#4251 #5033) @Kukks @dennisreimann
* Fixed setting of minimum or custom price for LNURL POS items (#5170 #5172) @Kukks
* Preventing entering of negative tips and discounts in POS (#5192 #5198) @rockstardev
* Fixing display of amount paid on Receipt page (#5195 #5197) @rockstardev
* Form invoice amount adjusters, useful for shipping and other addon amounts to the invoice (#5087 #5158) @Kukks @dennisreimann


### Improvements

* Improved Payment Requests List View (#3872 #5065) @TChukwuleta
* Improve create first store view (#5008 #5181) @dennisreimann
* Invoice lists: Show icons for payment methods (#5084 #5137) @dennisreimann
* Apps: Add direct file upload in item editor (#5086 #5140) @dennisreimann
* Add OpenSats supporters logo (#5202) @Kukks @Pavlenex
* Add recommended rate providers for UGX and RSD (#5166) @Kukks

## 1.10.3

### New Features

* Pull Payment: Support LNURL Withdraw with SATS denomination (#5041) @dennnisreimann

### Bug fixes

* Crowdfund: Fix JS errors in empty state (#5121) @dennisreimann
* The current preimage of a invoice's lightning payment method should be available via API (#5111) @NicolasDorier
* Dashboard: Limit "Top Items" to five (#5110) @dennisreimann
* ToolTip causes glitching when scrolling down on mobile (#4956) @dennisreimann
* LN payments failed to be detected on litd (#5104) @NicolasDorier
* Fix for LNDHub via LNbits integration (#5083 #4482) @dennisreimann
* Applying a discount in PoS with cart wasn't working (#5079) @NicolasDorier
* Refund: Fix overpaid option (#5076 #5066) @dennisreimann
* Do not crash when an invoice have an amount that is too big (#5070) @NicolasDorier
* NFC: Do not start scanning if unsupported (#5067) @dennisreimann
* Fix: Incorrect rounding in the receipt of PoS invoice (#5071 #5072) @NicolasDorier
* Crowdfund: Fix null pointer exception for topup type (missing price) (#5068) @dennisreimann
* Greenfield: Default currency missing from stores API (#5126) @dennisreimann

### Improvements

* Load wallet transaction list asynchronously to avoid timeout on large wallets (#5100 #4987) @NicolasDorier
* Receipt improvements (#5077) @dennisreimann
* Dashboard: Make invoice badges consistent with those on invoices list (#5108 #4969) @dennisreimann
* Make file management UI more useful (#5081) @Kukks
* After changing PoS items values, the JSON template should be indented @NicolasDorier
* Add extension point to template editor (#5080) @Kukks
* Querying a lightning address no longer generates an invoice each time (#5117) @NicolasDorier

## 1.10.2

### Bug fixes

* Fix: Stale data when fetching invoice after webhook (#5049) @Kukks
* Fix: Crash on migation of old instances (#5051) @NicolasDorier
* Fix: Hide sensitive info feature not working with custom theme (#5044) @dennisreimann
* Fix: Pay button not rendering on the invoice page (#5043) @dennisreimann
* Doc update: Remove id from create webhook endpoint; fix consistency. (#5045) @ndeet

## 1.10.1

### Bug fixes

* Point of Sale bug after filling out form Shop + cart (#5031) @Kukks

### Improvements

* Language translation update for el-GR

## 1.10.0

Notice: Due to the substantial disk space consumption, we are removing all data pertaining to past webhook deliveries (#5005).

This data, generally used for debugging integrations, will be regularly purged. Hereafter, any Webhook delivery data older than two months will be automatically deleted.

### New features

* In addition to the `Owner` and `Guest` role available for users of a store, it is now possible to create new custom roles and to adjust the permissions granted by `Owner` and `Guest`. (#4940) @Kukks
* Forms: It was only possible to configure a forms via some JSON configuration, we now have a nice UI editor for it (#4968) @dennisreimann @dstrukt
* Setting to hide sensitive info, such as balances and amounts (#4966) @dennisreimann
* Forms: Add multiline input (#4942) @dennisreimann
* In the refund workflow, make it easier to only reimburse overpaid amounts (#4934 #4812) @dennisreimann

### Bug fixes

* Fix: When using LNbank, payments would sometimes not be detected by BTCPay Server (dennisreimann/btcpayserver-plugin-lnbank#33) @NicolasDorier
* Fix: If a altcoins is disabled from BTCPay and payout processor is used, it would crash at restart (#4997) @NicolasDorier
* Fix: When the default currency of the store is SATS, the display on the dashboard was broken (#4994) @dennisreimann
* Fix: When using a LND node, multi path payments with custom records would not be detected as valid payment @dennisreimann

### Improvements

* Crowdfund and PoS app settings were saved in YAML, we are now using JSON. (#4792) @Kukks
* Add minrelayfee to payjoin request (#4689) @Kukks
* Improve invoice filtering UI (#4914) @dennisreimann @dstrukt
* Stop generating new addresses when a new payment is detected (#4984) @NicolasDorier
* Support Core Lightning v23.05 (#4970) @NicolasDorier
* Checkout v2: Improve expired paid partial state (#4827) @dennisreimann
* Improve create first store case (#4951) @dennisreimann @dstrukt
* Improve Refund UI/UX (#4934 #3839 #4812) @dennisreimann @dstrukt
* Prune old webhook delivery data (#5005) @NicolasDorier
* Can mark expired invoices as complete or invalid (#5006) @dennisreimann

## 1.9.3

### Bug fixes

* Fix: Missing Shopify link (#4945) @Kukks
* Rates: Fix advanced rules example formatting (#4926) @dennisreimann
* Crowdfund: Fix redirect URL fallback (#4943) @dennisreimann
* Greenfield: Apply store default payment method on invoice creation (#4947) @dennisreimann
* POS: Fix Firefox issues (#4950) @r0ckstardev
* Fix viewing arrays in the invoice details when set in metadata (#4954) @Kukks
* Do not crash checkout when attempting LNURL checkout through non-secure page (#4964) @Kukks
* NFC: Handle HTTP-related exceptions (#4965) @dennisreimann

### Improvements

* LN Settings: Show only node host name (#4927) @dennisreimann
* Checkout: Improve truncation of shown addresses (#4924) @dennisreimann

## 1.9.2

### Bug fixes

* Fix: Shop's new receipt and cart not displaying items correctly and missing additional information (#4890. @Kukks
* Fix: Email sent to PoS URL via POST not being inserted into email/custom form (#4810). @Kukks
* Fix: Regression causing payment request form data to not be saved in invoices (#4895) @NicolasDorier @Kukks
* Fix: After opening payouts page of a pull payment, then clicking on the store's `Payouts` menu would still show only the same pull payment's payout (#4788) @Kukks
* Fix: Optimized print view in receipt (#4916 #4902) @dennisreimann
* Fix: NFC and PoS print view not working without checking "Allow LNUrl for standard invoice". This superfluous option has been removed. (#4911) @NicolasDorier
* Fix: Automated payouts could hang the restart of the server. @NicolasDorier
* Fix: Missing validation on payout processor configuration @NicolasDorier

## 1.9.1

### Bug fixes

* Fix crash if auto detect language on checkout page, and the language couldn't be detected (Fix #4881) @NicolasDorier
* Error 500 when viewing Receipt Page (Fix #4884) @dennisreimann
* When updating to version v1.9.0 the mapping to the APP stops working (Fix #4882) @NicolasDorier

## 1.9.0

### Breaking change

As part of our effort to withdraw support for MySQL and SQLite, if you start BTCPay Server with `--sqlitefile` or `--mysql` without being in the context of a migration, your server will fail to start.

We introduce another flag, `--deprecated`, which allows you to start with SQLite or MySQL even if it is deprecated. We will remove this flag in version 1.10.

### New features

* Can customize invoice's metadata for payments received through LN Address. (#4855) @Kukks
* The payRequest of an invoice from LNUrl are now saved inside the invoice's metadata (#4855) @NicolasDorier
* NFC: If browser permission is already granted, do not require the merchant to click on the "Pay by NFC" button. (#4807 #4819) @dennisreimann
* Point of Sales bought items will now appear on the receipt (#4851) @Kukks
* Add payment proof to the receipt, such as transaction ID or Lightning preimage (#4782) @dennisreimann
* Checkout v2: Show when the payment still needs confirmation (#4778) @dennisreimann
* Wallet Transactions Export: Add BIP-329 support (#4799) @dennisreimann
* Invoice Details: Improve payments list and print view (#4817 #4783 #4729) @dennisreimann
* Can add labels to destination addresses in the Send Wallet (#4796 #4755) @dennisreimann
* Properly parse an imported wallet's xpub when it contains a fingerprint and keypath (#4781) @dennisreimann
* Forms can include HTML select components (#4726) @Kukks
* Checkout v2: Celebrate payment with confetti (#4727) @dennisreimann
* Checkout v2: Option to display amount in Sats in BIP21 case (#4730) @dennisreimann
* Store Email rules: Can send test emails (#4843) @Nisaba
* Store Email rules: Support HTML/Rich Text emails (#4843) @Nisaba
* Add presets to optimize checkout experience for retail use (#4756) @NicolasDorier
* Dashboard: Add labels for recent txs dashboard widget (#4831) @dennisreimann
* Allow any bolt11 invoice for pullpayments/payouts, regardless of expiry @Kukks

### Bug fixes

* If connection to Lightning node was interrupted, payments would be missed. (#4865 #4840 #4525) @NicolasDorier
* LN Address's Max sats payment was ignored. @NicolasDorier
* The preferred currency of a Point of Sale's App was ignored when paying through LNURL. @NicolasDorier
* The payRequest generated by LNAddress wasn't the same as the one generated by the callback (losing information about Min/Max spendable)
* With core lightning, getting payment by paymenthash wouldn't return the successful payment if the first one failed.
* Do not propose Lightning payment if the LN Node is dead (#4795 #3541) @Kukks
* Point of Sale: Fix escaped HTML entities in item title (#4798) @dennisreimann
* Fix: Labels added by payouts to transactions shouldn't show HTML markups (#4790) @dennisreimann
* If store user is Guest, "issue refund" shouldn't be an option (#4595 #3512) @Kukks
* Fix wrong data mapping to store data instead of store user data (#4874) @ndeet

### Improvements

* Checkout V2 will be the default for new stores (#4850) @NicolasDorier
* Improve UX for adding/removing labels on transaction view (#4796 #4706) @dennisreimann
* UI: Redesign Recovery Seed view (#4793) @TChukwuleta
* Polishing experimental custodian feature; see blog post soon (#4085) @woutersamaey
* Prevent people from starting with `--sqlitefile` or `--mysql` (#4772) @NicolasDorier
* Replace text in copy buttons with icons (#4699 #4764) @dennisreimann
* Plugins will be able to introduce new types of apps in addition to Point of Sale and Crowdfund (#4608) @Kukks
* Dashboard: App stats (#4775) @dennisreimann
* Update price display (#4736) @dennisreimann @dstrukt
* Store branding: Improve complementing text and accent colors (#4746) @dennisreimann
* UI: Improve pagination (#4828) @benalleng @dennisreimann
* Checkout V2: Remove `Pay by LNURL Withdraw` button if NFC isn't supported by the browser (#4822) @dennisreimann
* Greenfield: Improve documentation of invoice's metadata (#4869) @NicolasDorier

## 1.8.4

### Bug fix

* Fix notification's icon for payment after expiration  @dennisreimann
* Error when indexing invoices with some field that are too long (Fix #4771) @NicolasDorier
* Fix API breaking changefor payout processors (Fix #4752) @Kukks

### Improvements

* Add CORS for greenfield API (Fix #4758) @Kukks

## 1.8.3

### Bug fix

* Prevent XSS injection via VueJS (#4747) credit to @cupc4k3. @NicolasDorier
* Greenfield: Do not throw `missing-permission` error when no store on `/api/v1/stores` (#4735 #4748) @NicolasDorier

### Improvements

 * UI: Decrease content padding top on small screens (#4749) @dennisreimann
 * Checkout v2: Minor UI updates (#4734) @dennisreimann

## 1.8.2

### Bug fix

* Fix: Impossible to create invoice after migration from Sqlite (Close #4743)

### Improvements
* Add missing docs of store payment method criteria @Kukks

## 1.8.1

### New feature

* Add dropdown language selector in checkout v2 @dennisreimann

### Bug fix

* Avoid crash when some plugins are installed (#4725)
* Greenfield: Do not create if create API key is called on a non-existant user (Fix #4731)

### Improvements

* Remove superflous punctuation in some translations
* Update Polski translation
* Greenfield: Routes accepting a userId can now also accept userEmail (#4732)

## 1.8.0

Bear markets are for building: This version brings custom checkout forms, store branding options, a redesigned Point of Sale keypad view, new notification icons and address labeling.

Read more information in [v1.8.0 blog's post](https://blog.btcpayserver.org/btcpay-server-1-8-0/).

### New feature

* Generic Forms (#4561 #4668 #4697) @Kukks @dennisreimann
* Add labels to addresses (#4594) @Kukks
* Greenfield: Admins can create/delete API keys of any user (#4680) @NicolasDorier

### Bug fix

* Fix build and run scripts (#4655) @NicolasDorier
* Fix missing style tag around embedded CSS (#4659) @dennisreimann
* Fix crash during migration on some SQLite instances (#4623) @NicolasDorier
* Fix HTML injection in payment request/posData/receiptData (#4679) @NicolasDorier
* Show available plugins even when btcpay version conditions are not met (#4717) @Kukks
* Fix: It wasn't possible to use Point of Sale in an iframe if forms was asked to buyer (#4666 #4721) @dennisreimann @NicolasDorier

### Improvements

* Different icons for notifications (#2510) @dstrukt @dennisreimann
* POS: Track values (subtotal, discount, tip, total) individually (#4668) @dennisreimann
* Start using JSONB column instead of app side compressed data (#4574) @NicolasDorier
* Update transaction label display (#4700) @dennisreimann
* Remove JSON in strings from JObjects (#4703) @NicolasDorier
* Do not require docker for plugin restart @Kukks
* POS: Align Keypad centered vertically (#4690) @dennisreimann
* Greenfield: Show detailed Lightning routing error (#4722) @dennisreimann
* Add currency code to payment request list (#4709) @bolatovumar
* Translate Checkout v2 (#4710) @NicolasDorier

## 1.7.12

Update recommended for shared instances.

### Bug fixes

* Fix second order XSS: Harden file type input (#4635) @NicolasDorier
* UI: The standalone confirmation modal design was broken @dennisreimann
* Fix: Setting the password of a new created user via API shouldn't be required (#4534, #4647) @NicolasDorier
* Fix: If user get locked out, unlocking or deleting user fails (#4641, #4644) @NicolasDorier
* Fix: Migrating from SQLite was crashing in some conditions (#4623) @NicolasDorier
* Fix: Unable to Edit amount when cloning paid Payment Request (#4639) @NicolasDorier
* Webhook: Add missing model validation (#4636) @dennisreimann
* Checkout v2: Fix automatic redirect after paid (#4633) @dennisreimann

### Improvement

* Preferred paging count is saved into user preferences cookie (#4637) @dennisreimann
* Fix typo in error message when vault is opening a wallet from the wrong chain (#4640) @eltociear

## 1.7.11

### Improvement

* Better descriptions of some feature in the UI (#3831) @dstrukt @dennisreimann

### Bug fix

* Fix XSS on public instances #4629 (Credit to @d47sec) @NicolasDorier
* Fix an exception happening on some app with mapped dommain (#4622) @dennisreimann
* Fix error thrown in the pairing flow to woocommerce or other external apps (#4627 #4630) @Kukks
* Fix HTML appearing in pull payment's LN Url descriptions (#4624 #4630) @Kukks

## 1.7.10

### Bug fix

* After successful migration from SQLite or MySql, there is an error after a restart @NicolasDorier

## 1.7.9

### Bug fixes

* Fix: Top-Up Invoices display fiat amounts to 9 decimal places in emails (#4570) @Kukks
* LNURL NFC support did not work for lower amount invoices (#4618) @Kukks

## 1.7.8

With this release, we are providing a migration path for legacy MySql and SQLite installations.

If you are a BTCPay Server integrators such as developer of Raspiblitz, Umbrel, Embassy OS or anybody running BTCPay Server on SQLite or MySql, please refer to [the documentation](https://github.com/btcpayserver/btcpayserver/blob/v1.13.7/docs/db-migration.md).

While SQLite and MySQL should still be working for one year or two, we will not fix bugs related to those backend. (unless it impacts migration)

### New feature

* Add ability to migrate from MySQL/SQLite to Postgres backend. (#4614) Please read [the documentation](https://github.com/btcpayserver/btcpayserver/blob/v1.13.7/docs/db-migration.md). @NicolasDorier

### Bug fixes

* Fix: MySQL install were crashing during db update @NicolasDorier
* In case of the unified invoice, the LNURL wasn't correct (#4616, #4609) @dennisreimann
* Fixes missing uppercasing for the QR code in case of non-unified QR. @dennisreimann
* Fix: snort.social still didn't play with our lnaddress implementation (#4615, #4617) @dennisreimann

## 1.7.7

Some users experienced Error 500 after login on to BTCPay Server from the 1.7.6.
If it is your case, to update on docker deployments via the UI, you need to:

1. Start a browser session in incognito/private mode.
2. Browse to `https://{yourserver}/server/maintenance`
3. Hit update button

### Bug fixes

* Fix crash for installations supporting zcash or monero (#4610) @NicolasDorier

## 1.7.6

There are two vulnerabilities fixed in this release.
Those are not severe, as it requires the victim to actively click on a malicious link, but we recommend to update.

We also introduce a breaking change in the Greenfield API route `/api/v1/stores/{storeId}/rates/configuration/preview`. (#4607)
This breaking change shouldn't impact the majority of people.

### New features

* Make Lightning NFC built in (#4541) @Kukks
* Greenfield get app details (#4102) @bolatovumar
* Greenfield: Add store rates api (#4550) @Kukks
* Server Theme: Allow to unset CustomThemeCssUri @dennisreimann
* Store Branding: Add custom CSS option (#4459, #4527) @dennisreimann
* Store branding on invoice and receipts, payment requests and pull payments, point of sale and crowdfunding (#3842, #4568) @dennisreimann
* Add Greenfield API endpoint for pull payment LNURL items (#4472) @bolatovumar
* Greenfield: Add lightning payments list endpoint (#4407) @dennisreimann
* Add additional permission for pull payments (#4539) @Kukks

### Bug fixes

* Fix: Mark selected payouts as already paid had an unexpected result (#4579) @Kukks
* Fix: Payjoin wasn't always properly choosing utxo for optimal change (#4600) @NicolasDorier
* Fix: If PoS item code contains a /, LNUrl would not work (#4601, #4602) @NicolasDorier
* Fix: a bunch of open redirect (#4575). Credit to @gonzxph. @NicolasDorier
* Fix: Disqus integration in Crowdfunding store (#4580, #4572) @dennisreimann
* Fix: XSS on uploaded files to the file storage (#4567) Credit to @ctflearner. @NicolasDorier
* Fix: Greenfield currency rate should be strings (#4607) @NicolasDorier

### Improvements

* If a domain name is mapped to an app, always redirect the ugly /apps/{appId} to it (#4391) @dennisreimann
* Add missing CORS to LN Address/LNUrl route (Compatibility with Beach Wallet) (#4587) @NicolasDorier
* Make plugin able to register rate providers (#4551) @NicolasDorier
* Point of Sale: Improve merchant view (#4560) @dennisreimann

## 1.7.5

### New features

* Greenfield: Lightning addresses API (#4546) @kukks

### Bug fixes

* Fix several HTML injections (#4545) @NicolasDorier
* BIP21: Uppercase addresses only in QR, not in payment URL (#4553) @dennisreimann
* Checkout v2: UI fixes (#4552) @dennisreimann

### Improvement

* Checkout v2: Re-add LNURL for top-up invoices (#4556) @dennisreimann

## 1.7.4

Note for integrators such as Raspiblitz or Umbrel: As part of our effort to make BTCPay Server more welcoming to plugins, we have made a change that may impact you.

Previously, when a user uninstalled or installed a new plugin, BTCPay Server would prompt them to restart the server by clicking on a button. Prior to version 1.7.4, this restart button was not functional due to being coupled to our own Docker deployment stack.

As of now, the restart button will instead terminate the BTCPay Server process. The process manager, such as systemd or docker should then automatically restart BTCPay Server. Please ensure that automatic restart capability exists.

### Bug fixes

* Fix LNURL authentication as 2FA method (#4501) @dennisreimann
* Fix sync modal display (#4485) @dennisreimann
* Checkout: Fix cutoff language dropdown (#4486) @dennisreimann
* Point of Sale: Ensure only valid non-negative numbers in tip input (#4481) @bolatovumar
* Invoice export: Fix export all stores case (#4516) @dennisreimann

### Improvement

* After a plugin install or uninstall, restart now just kill the process instead of requiring SSH with docker install @NicolasDorier
* Checkout v2: Display and copy addresses (#4489) @dennisreimann
* Checkout v2: Configure countdown timer (#4471) @dennisreimann
* Unify 2FA login boxes (#4506) @dennisreimann
* Add extension points for dashboard (#4483) @kukks
* Text editor: Allow Twitter embeds (#4488) @dennisreimann
* Update preferred price source copy label (#4492) @dstrukt
* Display BTCPay Server version numbers in UI without zero suffix (#4521) @NicolasDorier
* Redesign plugin list items (#4528) @NicolasDorier
* Plugin development improvements (#4522 #4518) @NicolasDorier
* Greenfield: Add payment hash and preimage to Lightning invoices (#4520) @dennisreimann
* Greenfield: Add separate permission for viewing LN invoices (#4529) @ArttuPakarinen @dennisreimann

## 1.7.3

### Bug fixes

* Checkout v2: Fix modal iframe clipboard permissions (#4453) @dennisreimann
* Checkout: Fix cutoff language dropdown (#4465) @cdmoss
* Fix a crash on coin selection if we weren't able to guess the color of a label (053426) @kukks
* If using LNBank, LN invoices are not generated after upgrade to v1.7.2.0. You still need to also update the plugin. (#4458) @dennisreimann
* Fix BTCPay invoice not settling after successful Lightning payment (CLN + Lightning Charge) (#4383) @dennisreimann

### Improvement

* Make sure payment request print view doesn't show table header twice (#4447) @bolatovumar
* Automated payout processors shouldn't spam logs on shutdown (#4193) @NicolasDorier
* Checkout v2: Reduce Altcoin name on payment method pill (#4456) @dennisreimann
* Checkout: Make CSS and logo paths relative (#4354) @bolatovumar
* Checkout: Add persian language back (#4457) @NicolasDorier
* Frontend cleanups (#4449 #4463 #4473) @dennisreimann

## 1.7.2

### New features

* Greenfield: Add `DescriptionHashOnly` to Lightning invoice creation endpoint (#4411) @NicolasDorier
* Greenfield: Breaking change, `DescriptionHash` in the Lightning invoice creation endpoint has been removed (#4411) @NicolasDorier
* UI: Theme extensions (#4398) @dennisreimann

### Bug fixes

* Fix Output Descriptor parsing for WSH multisig case (#4402) @dennisreimann
* Greenfield: Fix lock user call return code and docs (#4377) @dennisreimann
* UI: Fix store selector transition (#4400) @dennisreimann
* PayButton: Fix CSP problems in Firefox (#4376) @dennisreimann
* Fix bitbank and yadio rate providers (#4432) @NicolasDorier
* Plugins built with newer version of BTCPay couldn't run on older version (#4441) @NicolasDorier

### Improvement

* Adapt LN payouts to handle unknown status (#4382) @Kukks
* Upgrade Bootstrap to v5.2.3; Design System improvements (#4380 #4409) @dennisreimann
* Wallet import: Surface detailed error messages (#4392) @dennisreimann
* Local file system storage as default (#4386) @dennisreimann
* Remove system plugins from the plugin list (#4429) @NicolasDorier
* Allow more then 20 accounts when using BTCPayServer.Vault (#4430) @dennisreimann
* Add BTCTurk rate provider (#4433) @NicolasDorier
* Rate provider: Use better default than Coingecko when creating a new store (#4416) @NicolasDorier
* Add DefaultDescription to LNURL withdrawal request (#4434) @bolatovumar
* Disabled amount/currency update for payment request with active invoices (#4390) @bolatovumar
* Add store logo to invoice receipt page (#4435) @bolatovumar
* Add links to docs and API in the footer (#4431) @NicolasDorier

### Miscellaneous

* BTCPay Server will work on Core Lightning 22.11 outside of the Docker deployment
* If running Core Lightning 22.11 outside of the Docker deployment, you don't need the plugin `invoicewithdescriptionhash` anymore
* Added support for running Core Lightning with `allow-deprecated-apis=false`

## 1.7.1

### New features

* Greenfield: API for create an invoice refund (#4238, #4181) @bolatovumar
* Greenfield: Add metadata to invoice webhook event (#4370, #4223) @bolatovumar

### Bug fixes

* Fix error HTTP 500 happening on Point of Sale (#4355, #4368) @NicolasDorier
* Some logos or images wouldn't show up properly if rootPath is used (#4367) @NicolasDorier
* Fix malformed manifest on PoS app (#4373, #4363) @dennisreimann
* Call to LND would start failing on some conditions @NicolasDorier
* Checkout v2: Fix for BIP21 case with default payment method other than onchain BTC (#4375) @dennisreimann

### Improvement

* Adjust currency name to be standard (#4369) @bolatovumar
* Language update in checkout v1 for pt-BR and sv cultures

### Miscellaneous

* Mark MySql and SQLite backend deprecated

## 1.7.0

### New features

* New version of the checkout as opt-in feature (#4157 #4276 #4345) @dennisreimann @dstrukt
* Request customer data with forms for email and shipping address (#4137) @Kukks
* Server settings: Add option to customize the instance logo (#4258) @dennisreimann
* Store settings: Add branding options (#4131) @dennisreimann
* Greenfield: Store Rates Config (#3931) @Kukks
* Greenfield: Get Lightning invoices (#4180) @dennisreimann
* Greenfield: Create payment request invoices (#4243) @NicolasDorier
* Greenfield: Allow marking payout status and payment proofs (#4244) @Kukks
* Greenfield: Wallet Objects (#4274 #4297) @Kukks @NicolasDorier
* Greenfield: Add crowdfund app create endpoint (#4068) @bolatovumar
* Add Lightning Service Torq (#4296) @maxwedwards

### Bug fixes

* Do not crash startup if ssh settings aren't correct (0286c7) @NicolasDorier
* UI: Fix missing timezone in browser dates (#4210) @dennisreimann
* PayjoinController could throw HTTP 500 in corner cases (#4215) @NicolasDorier
* Greenfield: The route to connect to a peer lightning node was always crashing (8b7921) @NicolasDorier
* Greenfield: Fix missing payment data (#4233) @dennisreimann
* Invoice's orderId equals to payreq id shouldn't appear part of the pay request (9e7326) @NicolasDorier
* Fix Public Node Info View for IPv6 addresses (#4247) @dennisreimann
* Confirm modal: Prevent form submit without confirmation (#4262) @dennisreimann
* Do not activate onchain payment method if node is unavailable (#4291) @Kukks
* Receipts: Fix amount paid discrepancy (#4287) @dennisreimann
* Minor UI fixes (#4209 #4221 #4232 #4253 #4311) @dennisreimann
* Show error message if reverse proxy domain isn't well configured (#4322) @NicolasDorier
* Update incorrect `monitoringExpiration` field for invoice API docs (#4348) @bolatovumar

### Improvement

* Refactor labels (#4179 #4297 #4347) @NicolasDorier
* Allow config to set default block explorer link (#4249) @Kukks
* Import xpub: Surface error details (#4205) @dennisreimann
* Sync modal improvements (#4260) @dennisreimann
* Remove asset bundle minifier (#4222 #4225) @NicolasDorier @dennisreimann
* Vault: Add warnings for Safari and Brave (#4226) @NicolasDorier
* Greenfield: Graceful return for in-flight HTLCs (#4252) @dennisreimann
* Greenfield: Docs improvements (#4231 #4235) @NicolasDorier @dennisreimann
* Add donate link to footer(#4239) @dennisreimann
* Improve access token pairing (#4237) @dennisreimann
* Lightning: Better handling for non-public nodes (#4263) @dennisreimann
* Use PluginLoader in the PluginPacker to prevent conflicts (#4277) @NicolasDorier
* Remove dead shitcoin MUE (c8a102) @NicolasDorier
* Unify payment request list with invoices (#4294) @dennisreimann
* POS: Validate cart cost with explicit amount (#4307) @Kukks
* Disable internal node options if no internal node configured (#4315) @NicolasDorier
* Use the plugin builder website instead of docker to fetch plugins (#4285) @NicolasDorier
* Update Code analysis (#4293) @JesterHodl
* Server Settings: Update Policies page (#4326) @dennisreimann
* Wallet Settings: Update speed policy wording (#4328) @ndeet
* Plugins: Add documentation link (#4329) @NicolasDorier
* Show the git commit of the current build of BTCPay (#4320) @NicolasDorier
* Disable receipts for payment request invoices (#4342) @Kukks

## 1.6.12

### New features

* Greenfield: Extend LN GetInfo data (#4167) @dennisreimann

### Bug fixes

* Always show overpaid amount if invoice is overpaid (#4192) @bolatovumar
* Fix custodian Swagger docs missing some path parameters (#4196) @AryanJ-NYC
* Fix receipts for Lightning Address invoices (#4169) @dennisreimann
* POS: Fix keypad view without custom amount (#4183) @dennisreimann @bolatovumar
* Fix truncated dates in wallet transaction list (#4191) @dennisreimann
* Update default value for "showCustomAmount" in Swagger docs (#4200) @bolatovumar

### Improvement

* The wallet transaction list use infinity scroll rather than pagination (#4074) @HamroRamro @dennisreimann
* Remove direct and temp link functionality from the File Storage (#4177) @daviogg
* Fix warning error when rebooting the server caused by some shitcoin currency pair format @NicolasDorier
* Add Invoice.OrderId to list of supported email interpolation strings (#4202) @bolatovumar
* Do not hide errors happening in tasks spawned by BaseAsyncService @NicolasDorier

## 1.6.11

### New feature

* Add support for updating POS app through Greenfield API (#3458) @bolatovumar
* Allow specifing fee block target for onchain payout processor (#4065) @Kukks

### Improvement

* Make POS and Crowdfund system plugins (#3987) @dennisreimann
* Enhance export function for invoices (#4060) @HamroRamro
* Create dynamic manifest for pos apps (#4064) @Kukks
* Update invoice amount description in Swagger template @bolatovumar
* Improve payout processors description (#4109) @woutersamaey
* Set explicit cursor style property on pay button with custom text (#4107) @bolatovumar
* Use mempool space as default block explorer (#4100) @junderw
* Improve Lightning Node setup examples (#4033) @dennisreimann
* Refactor QR functionality and improve wallet import support (#4091) @dennisreimann
* Sanitize filename for downloaded files (#4117) @dennisreimann
* Improve PayButton error page (#4129) @dennisreimann
* Consistent switch UI on Create Wallet views (#4135) @dennisreimann
* Point Of Sale: Custom amount disabled by default (#4126) @daviogg
* Improve "Advanced Settings" button (#4140) @dennisreimann
* Improve currency selection (#4155) @dennisreimann
* Add official Telegram link to footer (#4160) @daviogg
* Minor updates to security issues and bug reports doc (#4161) @Bangalisch

### Bug fixes

* Fix app-related API docs @bolatovumar
* Fix missing route hints option for LNURL invoices (#4077) @dennisreimann
* Scale-down PoS item image (#4076) @prusnak
* Ensure apps can be deleted through UI (#4080) @bolatovumar
* Make sure end date is after start date in Crowdfund app (#4084) @bolatovumar
* Show iframe when showing invoice in Shopify plugin (#4106) @bolatovumar
* LNURL max value is set to min when item type is minmum (#4115) @Kukks
* Fix Monero and Zcash nav extensions (#4124) @dennisreimann
* Add missing store ID to invoice links (#4128) @bolatovumar
* Fix pagination of wallet's transactions (#4150) @dennisreimann @NicolasDorier
* Remove redundant exception status from invoice state label (#4151) @bolatovumar
* Fix Store Settings nav highlight (#4138) @daviogg
* Fix crash on migration from old install (#4162) @NicolasDorier

## 1.6.10

### Bug fixes:

* Fix Wallet Transactions screen not loading in case of older payout labels (#4078) @Kukks
* Fix missing route hints for LNURL (#4077) @dennisreimann
* Fix API Docs url (#4061) @dennisreimann
* Fix Pay button logo and url (#4054) @dennisreimann

## 1.6.9

### Bug fixes:

* Revert #4031 @Kukks

## 1.6.8

### New feature:

* Edit Pull Payment UI (#4016) @daviogg
* Custodian Account Deposit UI (#4024) @woutersamaey
* Add Yadio rate provider (#4048) @bolatovumar

### Improvement:

* Add no rate found error message in Invoices (#4039) @HamroRamro
* Greenfield API docs improvements (#4041 #4035) @dennisreimann
* Allow binding ip and port for non ssl scenarios too (#4031) @Kukks

### Bug fixes:

* Fix crash when running BTCPay without BTC (#4038) @Kukks
* Fix edge cases around LNURL not providing invoice (#4034) @dennisreimann
* Fix store creation button distortion  (#4025) @bolatovumar
* Fix payout labels (#4032) @Kukks
* Handle hold invoices in ln payouts (#4032) @Kukks
* Save preimage of ln payouts when possible (#4032) @Kukks
* Fix crash on stores that had configured a payment method that is no longer supported (#4042) @Kukks

## 1.6.7

### Improvement:

* Improve LNDHub support @dennisreimann

### Bug fixes:

* Fix Kraken rate source (#4027) @Kukks

## 1.6.6

### Bug fixes:

* Ensure payout processors update state @Kukks

## 1.6.5

### Bug fixes:

* Fix crash when running BTCPay without BTC (#4017) @NicolasDorier

## 1.6.4

### Improvement:

* If a webhook is the loopback address, skip SSL verification @Kukks

### Bug fixes:

* Minor checkout UI fix (#4015) @dennisreimann
* Greenfield: Update webhook would reset the secret (#4010) @Kukks
* Fix crash when BTC network isn't available (#4007) @Kukks
* Make InvoicePaymentSettled return correct afterExpiration value (#3966) @Kukks
* Greenfield: Allow tagging a transaction even if it hasn't been yet broadcasted @Kukks

### Improvements:

* The invoice filter dropdown list labels should be "Settled invoice" rather than "Paid invoice" (#4000 #3573) @BitcoinABee

## 1.6.3

### New feature:

* Point of Sale: Add discount option for Keypad view (#3991) @bolatovumar

### Bug fixes:

* When a payjoin label was applied, coin selection filter would not work (#3986) @Kukks
* When a payjoin happened with a receive address wallet, the payjoin label was not applied (#3986) @Kukks
* Crowdfund: Show free when invoice is fixed and 0 amount in apps (#3994) @Kukks
* Crowdfund: Animations on crowdfund not enabled broke JS (#3994) @Kukks
* Crowdfund: Perk expansion in crowdfund was broken (#3994) @Kukks
* Redirect instead of show 404 on 0 amount invoices (#3904) @Kukks

### Improvements:

* A few design brush up @dennisreimann @dstrukt
* Coin Selection: Fix responsive display (#3992, #3985) @dennisreimann
* Point of Sale: In the receipt, the Order Id is now a link pointing to the point of sale (#3995) @Kukks

## 1.6.2

### Bug fixes:

* Fix: Cannot withdraw refund (payouts) with LNURL (#3953 #3953) @Kukks
* Fix: Cannot withdraw refund (payouts) with LN Address (#3953 #3960) @Kukks
* Fix: Missing pager in the wallet transaction list @NicolasDorier
* Fix: webhook "Send specific events" display issue (#3959) @rustywave

### Improvements:

* Added HRF and Strike to the list of supporters #3965 @dennisreimann
* Invoice summary: Fix indentation and heading levels (#3956) @dennisreimann

## 1.6.1

This fix a critical issue introduced by 1.6.0.
If you are using altcoins integration, you need to update urgently as some change rate may be inverted for some pairs.

### Bug fixes:

* Fix stack overflow if ripio rate provider is unavailable @NicolasDorier
* Fix: For some asset pair the kraken rate was inverted (#3957) @NicolasDorier

## 1.6.0

In the past six months, we fixed a critical security vulnerability in one of BTCPay's versions. The security vulnerability has been disclosed responsibly, and we granted a bounty to the security researcher who discovered it. As far as we know, this particular vulnerability has not been exploited in the wild as it depends on multiple factors. For security reasons, we will not publicly disclose details yet. Timeframe for public disclosure is 6-12 months. We already have a CVE number reserved for it.

It's very likely that by updating BTCPay Server in the past six months, you've already patched this vulnerability. To be safe, update your instance if you haven't done so in a long time.

### New features:

* Dashboard: Add Lightning balances and easy access to lightning services (#3838) @dennisreimann
* Dashboard: Add Point Of Sale data (#3897) @dennisreimann @dstrukt
* Greenfield: Basic API Get and Delete operations for apps (#3894) @bolatovumar
* Greenfield: Add Lightning balance endpoint (#3887) @dennisreimann
* Greenfield: Allow excluding unconfirmed UTXOs when creating a new transaction (#3737) @bolatovumar
* Checkout: Public invoice's receipt (#3612) @Kukks
* Can disable TLS certificate check for email servers @NicolasDorier
* Can add sender's name to any field accepting an email destination, for example `Nicolas Dorier <blah@example.com>` rather than just `blah@example.com` (#3891) @NicolasDorier
* Support LNURL Withdraw in payouts (#3709) @Kukks
* Can send parametized emails based on invoice events (#3611) @Kukks
* Dashboard: Added toggle button to switch to store default currency (#3752) @SakshamSolanki @dennisreimann
* Support Lightning node connection string with onion addresses (#3845) @Kukks
* New rate provider: BUDA a chilean exchange (#3766) @Kukks
* Add Refunds list to Invoice details page (#3815) @Kukks

### Bug fixes:

* UI: Fix cancel plugin command (#3903) @dennisreimann
* Crowdfunding: Fix the links for the default Quake sounds (#3745) @dennisreimann
* UI: Fix nav height issue on mobile devices (#3888) @bolatovumar
* UI: Fix mark all notifications as seen return URL (#3848) @dennisreimann
* UI: When disabling a user, then it as an admin, attempting to remove or enable the user would fail while showing success in the UI (#3829 #3832) @rustywave
* Deleting an admin gives a 500 error, and cannot disable the same user (#3785 #3818) @rustywave
* Fix some rate providers (#3813) @Kukks
* Dashboard: Do not display archived invoices in recent invoices (#3783) @dennisreimann
* Error happening when broadcasting transactions weren't shown in the UI @NicolasDorier
* If LNURL for standard invoice was disabled, and PoS print view used, the QR code would throw error 404 (#3930) @Kukks

### Improvements:

* Don't show "Set up a Lightning node" when LN is not supported (#3935) @bolatovumar
* Redirect to invoice details instead of list upon creation (#3936) @bolatovumar
* Better UI/UX for on-chain send and receive (#3921) @dennisreimann @dstrukt
* Add refund badge to invoice lists (#3918) @Kukks
* Creating and editing a payment request now redirect to the payment request list (#3825) @rustywave
* Crowdfunding: Several UI/UX improvement for the settings (#3708 #3488) @dennisreimann @dstrukt
* Improve the refund flow (#3715 #3731) @dstrukt @dennisreimann
* Improve email settings validation and UX (#3891) @NicolasDorier
* Add spam rate limits for public invoice endpoints (#3782 #3889) @NicolasDorier
* Greenfield doc: Adding description to `speedPolicy` parameter (#3877) @ndeet
* UI: Improvement of Crowdfund & PoS Modal (#3806) @dstrukt @dennisreimann
* Server Settings: Consolidate Storage and Files (#3863) @dennisreimann
* Move `View` action to the `Name` column in Payouts & Payment Requests (#3873) @dstrukt @dennisreimann
* UI: Properly report Shopify errors when testing new settings (#3853) @NicolasDorier
* Mobile header improvements (#3826) @dennisreimann
* Notification modal improvements (#3784) @dstrukt
* Improve payouts UI (#3792) @dstrukt @dennisreimann
* Update language to explicitly request view-only wallet files (b1f62f74cde09d124fe308f5af9e255522add288) @sethforprivacy
* Open public app views in new tab/window (#3920) @dennisreimann

## 1.5.4

### New features:

* Allow resending verification email for users (#3726) @bolatovumar

### Bug fixes:

* Allow pull payments denominated in SATS to be claimed (#3778) @dennisreimann
* Balance was not updated after a wallet rescan @NicolasDorier

## 1.5.3

### New features:

* Add an experimental mode for new features (#3772) @NicolasDorier
* Wallet transactions export (#3744) @dennisreimann

### Bug fixes:

* Fix: Invoices from shopify had empty orderId (#3777 #3769) @NicolasDorier
* Lightning: Allow specifying explicit amount for invoices (#3753) @dennisreimann
* Make login and password not required for sending email (#3764) @bolatovumar @NicolasDorier
* Fix labels not showing multiple payouts payments (#3729) @Kukks
* Fix overflowing text in order ID field in invoices table (#3765) @bolatovumar
* Fix a couple of mobile display issues (#3759) @bolatovumar
* Fix unwanted alert list marker for single error in payout's validation form, issue #3583 MrPaz
* Fix a bunch of open redirect vulnerability @NicolasDorier (Thanks to Iman Sharafaldin @ImanOracle for reporting those)
* Fix Automatically Approved column in pull payment was always false, even if automatic approval was activated (#3693) @bolatovumar

### Improvements:

* Performance improvement when lot's of invoices are pending (#3774) @NicolasDorier
* Remove of an unused table in postgres (#3773) @NicolasDorier
* Remove some logs from the payout processor @NicolasDorier
* Payout Processors: Use friendly name in delete confirmation (#3758) @dennisreimann
* Wallet display improvements (#3755) @dennisreimann
* Some UI improvements @dstrukt

## 1.5.2

### Bug fixes:

* Various internal fixes @NicolasDorier @Kukks
* Various UI fixes (#3702 #3721) @dennisreimann
* Updated Payout processor Label for setting interval (#3698) @Bangalisch
* Update validation of crowdfund app settings (#3708) @bolatovumar
* Fix POS styling (#3713) @ishristov

### Improvements:

* Do not always provide counting in list views (#3696) @NicolasDorier
* Lightning: Catch and display external service error (#3710) @dennisreimann
* Add dark mode option for public pull payment and payment request views (#3707) @dennisreimann
* Show Shopify Order Id instead of Shopify order internal id (#3718) @Kukks

## 1.5.1

### Bug fixes:

* Do not show balance if can't get the balance (#3695) @NicolasDorier
* Fix performance issue on dashboard for big wallets (#3694) @NicolasDorier
* Do not crash if /apps/{appId} do not exists @NicolasDorier

### Improvements:

* Remove logs about pending invoices @NicolasDorier
* Add missing swagger doc for auto approval of payouts @Kukks

## 1.5.0

### New features:
* DASHBOARD!!! (#3530 #3629 #3631 #3654) @NicolasDorier @dennisreimann @dstrukt
* Payout Processors (#3476) @Kukks
* Allow pull payments, refunds to be automatically approved (#1851  #3682) @Kukks
* Greenfield: Add transaction info for on chain wallet (#3561) @bolatovumar
* Greenfield: Add label filter for on chain wallet transaction (#3588) @bolatovumar
* Greenfield: Add lightning payment info (#3557) @dennisreimann
* Greenfield: Add description hash to CreateLightningInvoiceRequest (#3559) @dennisreimann
* Allow Users to be disabled/enabled (#3639) @Kukks
### Bug fixes:
* Various UI fixes (#3599 #3577 #3624 #3642) @leesalminen @bolatovumar @dafunction @dennisreimann
* Fix bug when bumping fee (#3608) @bolatovumar
* Fix bug around Pay button html generator (#3646) @dennisreimann
* Fix Lightning addresses not being deleted after removing store (#3638) @Kukks
* Fix payment request redirect url (#3672 #3673) @dennisreimann
### Improvements
* Add additional rate providers as supported from CoinGecko @NicolasDorier
* Allow default payment method for Pay button (#3606) @bolatovumar
* Link directly to services from Lightning wallet page (#3593) @dennisreimann
* Use the store's default currency when creating entities (#3585) @dennisreimann
* Specify PayJoin enabled in Payment Link heading (#3614) @orangesurf
* LNURL: Use Lightning description template in LNURL metadata (#3667) @dennisreimann
* Design updates (#3647 #3653 #3565) @dennisreimann @dstrukt
* Hide empty plugins section (#3643) @dennisreimann
## 1.4.9

### Bug fixes:
* Fix plugin installer @Kukks
* Fix text around shopify settings @pavlenex

## 1.4.8

### New features:
* Greenfield: Send email via store (#3181) @woutersamaey @Kukks
* Greenfield: Configure store email settings (#3554) @Kukks
* Greenfield: Create lightning invoice with description hash (#3559) @dennisreimann

### Bug fixes:
* Fix crash on Wallet send page @bolatovumar
* Various UI fixes (#3519 #3522 #3543 #3553 #3584 #3578) @dennisreimann @bolatovumar @dafunction
* Fix plugin listing error due to Github rate limiting (#3502) @Kukks
* Fix shopify integration (#3589) @Kukks
* Fix order id in invoices updating (#3521) @woutersamaey
* Fix missing permissions in API keys creation pages @Kukks

### Improvements
* Various improvements around plugin system @dennisreimann @kukks
* Various tweaks around copy in UI @phershbe @dennisreimann @Kukks @pavlenex

## 1.4.7

### New features:

* Plugins: Expose file service @Kukks
* Plugins: Allow writing Greenfield API endpoints (#3495) @dennisreimann

### Bug fixes:
* Fix Shopify configuration UI due to shopify changes (#3479) @Kukks
* Various fixes related to store context (#3505) @dennisreimann @Kukks
* Various fixes related to plugin system @dennisreimann @Kukks
* Add missing documentation for wallet generation Greenfield API @Kukks
* Fix broken modal views on mobile (#3504) @dennisreimann
* Custom amount option in point of sale print view was not showing  (#3503) @Kukks
* Fix code copying buttons (#3489 #3499) @dennisreimann @bolatovumar
* Various UI fixes @dennisreimann @bolatovumar

## 1.4.6

### New features:

* Greenfield: Exposes LNUrl's comment and LN address in invoice's payment method (#3427) @Kukks
* Greenfield: Add maxFeePercent/maxFeeFlat to the lightning payment API (#3454) @dennisreimann @NicolasDorier
* Greenfield: Find 1 user by ID or by email, or list all users. (#3176) @woutersamaey

### Bug fixes:

* Fix: All PSBT flows were crashing @NicolasDorier

### Improvements:

* UI: Add border for mobile menu (#3477 #3469) @dennisreimann @dstrukt
* UI: Sticky headers improvements (#3471) @dennisreimann
* UX: Remove payment methods not currently configured when creating invoice (#3394) @bolatovumar
* UX: Add pull payment grouping options (#3177) @bolatovumar
* UI: Redesign Wallet UI (#3408) @dennisreimann @dstrukt
* UI: Remove storeid from the invoice's filter, as it is implicit @NicolasDorier

## 1.4.5

### New features:

* Ability to bump fees of transactions and invoices via CPFP (#3395) @NicolasDorier
* Add ability to add description to pull payment (#3363) @bolatovumar
* Greenfield: Can add store guest/owner to a store (#3425) @Kukks

### Bug fixes:

* Fix payment request archival actions (#3443) @dennisreimann
* Fix: filtering paid invoices in the invoice list wasn't working anymore (#3434) @dennisreimann @NicolasDorier
* Fix: Clicking any per-store nav links from the pairing approval page fails with 404 (#3431 #3438) @dennisreimann

### Improvements:

* UI improvements for the crowdfund settings (#3437 #3422) @dstrukt @dennisreimann
* Redirect to transactions list after wallet creation (#3451) @dennisreimann
* Setup guide: Link wallet setup always to BTC (#3442)

## 1.4.4

### Bug fixes:

* Ensure compresed public key is used for SIN generation even if uncompressed key was provided (fix #3432) (#3433) @CherryDT
* After login, redirect user to the main page even if a root app configured (#3429) @NicolasDorier
* docker-entrypoint would crash if missing ssh pubkey, but not the private key @NicolasDorier
* Error messages when starting BTCPay Server where not shown (Fix #3404) @NicolasDorier

### Improvements:

* UI: Use sticky headers for pages with tab navigation. (#3416) @dennisreimann
* UI: Prevent initial scroll to section nav (#3411) @dennisreimann

## 1.4.3

### Bug fixes:

* Ensure the swagger doc is semantically correct (#3390) @bolatovumar
* Fix crashes with some plugins (#3401) @Kukks
* Fix crash of payment request list (#3392) @NicolasDorier
* Reference correct payment type definition for webhook events in Swagger docs @bolatovumar
* Fix pay button type comparison (#3403) @dennisreimann
* No JS error in crowdfund if canvas unavailable @NicolasDorier
* Bump z-index on header (#3393, #3377) @bolatovumar

### Improvements:

* Delete user preferences cookie on logout (#3379) @dennisreimann
* Pay Button Alert: Add missing alert-link classes (#3397)
* Fix pay button type comparison (#3403 #3403) @dennisreimann
* Various CSS UI adjustment @dstrukt

## 1.4.2

### Bug fixes:

* Newly created guest cannot login (#3373) @dennisreimann
* Guest users shouldn't see Payouts menu item @NicolasDorier
* Add plugins link in server nav @Kukks

## 1.4.1

### Bug fixes:

* Fix: Existing Lightning addresses were not loaded (#3367 #3368) @Kukks

## 1.4.0

BTCPay Server started in August 2017 and meanwhile has been evolving incrementally thanks to the feedback of the community.

It was finally time to cleanup the UI/UX and technical debt we accumulated over the years.

We enumerate here a lot of new features and bug fixes, but we do not enumerate the UI/UX changes, we dedicated a separate [blog post for this topic](https://blog.btcpayserver.org/btcpay-server-1-4-0/).

The heavy lifting of this work has been mainly brought to you thanks to the collaboration of @dstrukt and @dennisreimann.
We thank also all the testers we brought us feedback, and all of you who participated in the weekly design meetings.

The work on the UI/UX is however never over and we will keep on improving it based on your feedback.

Note: If you are using our docker deployment on a raspberry pi 4, there is a small chance your docker version does not support the new docker image.
If you have any issue with raspberry pi 4, you need to update your docker version following steps on [this blog post](https://blog.samcater.com/fix-workaround-rpi4-docker-libseccomp2-docker-20/).
Note that you do not need to update libseccomp2, our update process does this for you automatically.

### New features:

* Greenfield: Add a `missingPermission` field to 403 errors (#3195) @NicolasDorier @woutersamaey
* Support for new TLS version of SMTP server (#3202) @NicolasDorier
* Greenfield: Added field "StoreId" to a Payment Request (#3223) @woutersamaey
* Greenfield: Can create a payment request without specifying currency (would then use store's default currency) (#3222) @NicolasDorier
* Add login code, for easy login to BTCPay Server via a mobile device (#2504) @Kukks
* Add LNUrl Auth support as second factor auth (#3083) @Kukks
* Batch unarchive invoices (#3264) @dennisreimann

### Bug fixes:

* Fix: BTCPay would crash if running in an unexpected working directory (#1894 #3295) @NicolasDorier
* Fix: Can't add security device on safari (#3197 #3322) @Kukks
* If a root path was used, the Notification dropdown wouldn't automatically fetch new notifications @NicolasDorier
* Clipboard wasn't working over http, mainly used in at home setups (#3296) @dennisreimann
* Greenfield: Creating a payment request would fail if expiry was specified (#3222) @NicolasDorier
* In wallet's receive if you copy a p2sh address, it would be truncated (#3218) @dennisreimann
* Shopify: Fix partial payments. Generate an invoice based on outstanding amount instead of total. (#3193 #3203) @Kukks
* BTCPay Server instance sends 2 emails after invoice is set as expired, paid or confirmed/complete (#968) @NicolasDorier
* Greenfield: Payment Method update was impossible if using internal ln node while being guest (#2860) @NicolasDorier
* Checkout: Error when changing payment method in invoice (#3075) @dennisreimann
* Greenfield: `created` field of payment request should be a unix timestamp @woutersamaey (#3221)
* Fix LN Node availability check (#3189) @dennisreimann
* Fix CSP violations in payment button page (#3334) @dennisreimann

### Improvements:

* Use the invoice terminology Processing/Settled in the UI rather than Paid/Confirmed/Complete.
* Add loading indicator for "Pay" button in POS terminal app (#3342 #3336) @bolatovumar
* Do not use uppercase in urls (#921) @NicolasDorier
* Add a copy Tor URL in the footer (#2692 #3290) @dennisreimann
* Improve permissions error messages of Greenfield API (#3256 #3212 #3220 #3204 #2795) @NicolasDorier @Kukks
* Greenfield API: Remove redundant/unused parameters in payment methods @bolatovumar
* Greenfield: Getting the fee rate should work with CanViewStoreSettings permission (#3217) @woutersamaey
* Add suggestion list for currency text inputs (#3347) @NicolasDorier
* Add warning about the security tradeoff the paybutton (#3340) @NicolasDorier
* Migrating from .NET 3.1 to .NET 6.0 @NicolasDorier
* Use C# 10.0 @NicolasDorier

### Breaking changes:

* If you activated plugins, you will need to update them.
* We removed support for ETH/ERC20
* Greenfield: `created` field of payment request should be a unix timestamp @woutersamaey (#3221)
* Some Rapsberry PI 4 deployment with old version of docker might experience issues (see [this blog post](https://blog.samcater.com/fix-workaround-rpi4-docker-libseccomp2-docker-20/) to update docker, libseccomp2 is already updated as part of our update flow)

## 1.3.7

### Improvements:

* Update of Bitbank rate provider (#3157) @junderw

### Bug fixes:

* Fix visual bug when decoding PSBT (#3172) @dennisreimann
* Swagger fixes: improve API docs and property types (#3170) @woutersamaey
* Fix copy pay button code (#3175) @dennisreimann
* Fix LN Node availability check (#3189) @dennisreimann
* `available` property of nodes returned by /api/v1/server/info wasn't actually set (ee1a034c0ab7744a2988e5da874084bc7dfa8b73) @NicolasDorier
* Format perk value correctly in crowdfund app (#3141) @bolatovumar
* Invoice page: Dropdown magically disappears (#3167 #3169) @trigger67

## 1.3.6

### Improvements:

* Fix breaking changes of LND API 0.14 @NicolasDorier

## 1.3.5

### Bug fixes:

* Fix: Checkout page of for invoices of 0 amount shouldn't crash, but 404 @NicolasDorier
* Swagger doc: Fix type of property cryptoCode (#3088) @ndeet
* Fix bug with fraction amount display in crowdfund app (#3098) @bolatovumar
* Swagger doc: Update Swagger docs for webhook event types (#3104) @bolatovumar
* Payout/pull payment page would crash if no payment method are set on the store @satwo

### Improvements:

* Add crypto code for invoice and pull payment payout API response (#3099) @bolatovumar
* Prevent creation of on-chain invoices below the dust limit (#3082) @satwo


## 1.3.4

### Bug fixes:

* Fix: Do not crash when redirect url is not provided to Authorize page @Kukks
* Fix: Disabling lightning should also disable LNURL @Kukks
* Fix: Paging in payouts did not take additional parameters in consideration @Kukks
* Fix: Payout actions button was misaligned @Kukks
* Fix: Amount validation for payout creation min amount was missing @Kukks

### Improvements:

* Point of Sale Print view improvements (#3050) @satwo @dennisreimann
* Upgrade to Bootstrap 5.1.3 @dennisreimann
* Updates display names (#3036) @dstrukt

## 1.3.3

### Bug fixes:

* LNAddress wasn't working if the store supported an altcoin @NicolasDorier
* Fix maintainance view @dennisreimann

## 1.3.2

This feature include a critical security patch. The vulnerability impacts owner of shared instances which share their internal lightning nodes. Credits to @yilakb to have noticed us.

### New Features:

* Greenfield: Adds the Archive status to Invoice model @TheHazeEffect
* Greenfield: Add pagination to the get invoices operation @TheHazeEffect

### Bug fixes:

* Crowdfunding topup invoice doesn't work when there isn't a perk added (#3048 #3064) @satwo
* Crowdfund: Fix perk value display (#3060) @dennisreimann
* Lightning address payment would fail if millisatoshi is not 0 mod 1000 on LND (#3056) @NicolasDorier
* The Test Connection feature during lightning setup was hidding cause of failure @NicolasDorier
* Creating a new invoice in payment request with LNURL activated would crash @NicolasDorier
* Improve error reporting in (#3065) @NicolasDorier
* After loading the Update PoS Settings page and selecting an item to edit, it will always show the price type selected as Fixed regardless of what the actual price type is. (#3049) @fabu21
* Fixes label on Point of Sale page (#3037) @dstrukt

### Improvements:

* If no default payment method, the fallback should be in order of preference: BTC, then Lightning (via BOLT11)
* UI Improvement of the maintenance page @dstrukt
* In the invoice's details page, show the url of webhook's deliveries (#3034) @satwo
* Improves upload button for files  (#3044) @dstrukt

## 1.3.1

### Bug fixes:

* Fix: The checkout page would reload the page when changing payment method, causing annoying an annoying flickering @NicolasDorier
* Fix: When browsing to BTCPay with explicit paymentMethodId such as `https://btcpay.../i/{invoiceId}/{paymentMethodId}`, it was impossible to switch to any other payment method @NicolasDorier

## 1.3.0

### Improvements:

* Various Bootstrap related updates (#2785 #2841 #2870 #2893 #2915 #2932 #2957) @dennisreimann @dstrukt @bolatovumar
* Various GreenField API improvements (#2817 #2880 #2905 #2934) @bolatovumar @kukks @woutersamaey
* PSBT UI improvements (#2713) @dennisreimann
* Revamp Theme system (#2794 #2927) @dennisreimann @dstrukt
* Revamp confirmation modals (#2614) @dennisreimann @dstrukt
* Unify Fido2 authentication under two-factor tab (#2866) @dennisreimann
* Remove slack link (#2887) @dstrukt
* Improve warning when creating invoice without wallet (#2844) @bolatovumar
* Improve public LN node info (#2876) @dennisreimann
* Adds social links to footer @1nF0rmed
* Switch to offcanvas navigation system @dennisreimann
* Crowdfund public UI re-design (#2918 #2926 #2938) @dennisreimann
* Remove Coinswitch entirely @kukks
* Improve display and structure of payment related configuration (#2945) @dennisreimann
* Coin selection improvements (#2956) @dennisreimann
* Add Passport hardware wallet option to the wallet import screens (#2962) @BitcoinQnA
* Improve language dropdown UX (#2972 #2976) @dennisreimann @satwo
* Add paging to pull payments list page (#2997) @kukks
* Pull payments & Payouts moved to store from wallet pages (#2987) @kukks
* Add number formatting in crowdfund app @bolatovumar
* Improve the language dropdown of the checkout (#2971) @satwo
* Validation of payment method criteria fails silently in keypad-only PoS (#2991) @satwo

### New features:

* Taproot support (#2830 #2837) @sageprogrammer @nicolasdorier
* Specify default payment method through UI and Greenfield API (#2815 #2986) @bolatovumar @NicolasDorier
* Disallow cancelling payment request when "Allow payee to create invoices in their own denomination" is not enabled (#2843) @bolatovumar
* Support custom currencies for Pay button generator (#2896) @bolatovumar
* Show total balance on wallets list (#2882) @maxdignan @dennisreimann
* Greenfield: Payment Settled Webhook event (#2944) @kukks
* Add ability to set invoice status from details page (#2923) @bolatovumar
* Add ability to accept tips in POS terminal (#2983) @bolatovumar
* Add ability to wipe all the transactions of a wallet for admins (#2857) @NicolasDorier
* Allow User to delete own account (#2949)  @kukks
* Allow email notifications when creating invoices from Web UI (#2959) @sipsorcery
* Dev Cheat mode (#2672 #2965) @NicolasDorier @woutersamaey
* Add support for CryptoMarket exchange rates (more accurate rates for Chilean Pesos, Brazilian Reals and Argentine Peso) @bolatovumar
* Add support for rpio exchange rate (close #2960) @NicolasDorier
* Greenfield: Provide negative undue when overpaid. (#2936) @kukks
* Support topup invoices in apps (#2958) @kukks
* Support Lightning in Pull Payments. (#2958) @kukks
* Support LNURL and Lightning address in Pull Payments (#2958) @kukks
* Add boolean overPaid to the invoice settled webhook @NicolasDorier
* Ability to display and update the appname in crowdfund and PoS @satwo
* Add ability to require refund email from app level @bolatovumar
* Azerbaijan support for the checkout (Orkhan Guliyev)

### Bug fixes:

* Fix Summernote editor (#2829) @dennisreimann
* Fix topup invoices not created when payment method criteria specified (#2847) @bolatovumar
* Check for empty theme URI before saving theme settings (#2851) @bolatovumar
* Signing a transaction with too many inputs (around 500), should not timeout @nicolasdorier
* Fix Vault issues: If signing took more than one minute, the connection to HWI would drop @nicolasdorier
* Fix CSP issues (#2872 #2946 #2954) @nicolasdorier @dennisreimann  @bolatovumar
* Fix issues with Authorization Request page (#2894) @bolatovumar
* Do not activate payment methods for non-new invoices @nicolasdorier
* Fix camera not working on wallet send (Fix #2922) @nicolasdorier
* Properly handle InvoiceMetadata string properties (Fix #2906) @NicolasDorier
* fix: Plugins disabled message never dissappers even after re-enabling it. @kukks
* Fix: Impossible to see relative time of transaction in wallet list @NicolasDorier
* Fix bug: Importing seed with Is hot wallet checked was not working (#2966) @NicolasDorier
* fix pos app logo (#2977) @satwo
* Fix cryptic error message issue (#2978) @Bananenbieger123
* Fix BIP21 pull payment support (#2985) @kukks
* Fix: favicon wasn't shown if using rootpath @NicolasDorier
* Fix: The redirect url of crowdfund invoices wasn't set correctly if rootpath is used @NicolasDorier
* Fix: Many SVG assets were not showing properly if rootpath is used @NicolasDorier
* Fix: Fonts and Home background not loading properly when using rootpath @NicolasDorier
* If the local culture of the server was not english, numeric values greenfield were not properly interpreted @NicolasDorier
* Default payment method settings was not working properly @satwo @NicolasDorier
 * Fix scanning of animated QR codes (#3003) @dennisreimann

## 1.2.4

Minor bug fixes release, update recommended for shared hosting. (#2851)

### Bug fixes

* If `Only enable the payment method after user explicitly chooses it` is enabled for a store and a payment method is unavailable, the server could become unresponsive. @NicolasDorier
* Authorize API key page was broken when trying to select specific stores (#2858) @bolatovumar
* The /docs page was broken in 1.2.3 due to CSP @NicolasDorier
* Fixing crashes happening when someone migrate from BTCPay Server altcoins edition back to bitcoin only @Kukks

## 1.2.3

This release fixes three XSS vulnerabilities. Those vulnerabilities only impacts shared BTCPay instances.
Special thanks to Ajmal "@b3ef" Aboobacker and Abdul "@b1nslashsh" muhaimin for finding them who contacted us through @huntrdev.
See [1](https://huntr.dev/bounties/ffabdac8-7280-4806-b70c-9b0d1aafbb6e/), [2](https://www.huntr.dev/bounties/32e30ecf-31fa-45f6-8552-47250ef0e613/) and [3](https://huntr.dev/bounties/0fcdee5f-1f07-47ce-b650-ea8b4a7d35d8/).

### Bug fixes:

* Use CSP to prevent future XSS vulnerabilities. (#2856, #2863) @NicolasDorier
* Fix XSS vulnerabilities in summernote, the rich text editor (#2859) @dennisreimann
* The page could crash if the user clicks too many time on Notificate 'Mark as Seen' @NicolasDorier
* Fix plugins page crashing @Kukks
* Fix page crash of the perk editor in the crowdfund settings when the title is not set @dennisreimann
* Do not generate payment methods when 0 amount invoice (#2776)
* When using the BTCPay Vault, some hardware wallet types were considered unknown @NicolasDorier

## 1.2.2

# Bug fixes:

* It was impossible to send from the wallet to more than two destinations (#2825) @NicolasDorier
* Fix rounding issue in the invoice refund flow (#2778, #2810) @NicolasDorier
* When cloning an expired payment request, the new payment request was also expired (#2820) @dennisreimann
* Fix instructions to import a coldcard wallet via file upload (#2809) @mandelbit
* Lightning payments should not be proposed for top-up invoices (#2772, #2780) @bolatovumar
* Typo fixes (#2774) @jorisvial
* Fix payjoin client to properly handle receiver using output substitution (#2677) @NicolasDorier
* The checkout would crash for some client if automatic detection of language was checked, and the browser was not setting the accepted language @NicolasDorier

## 1.2.1

### Bug fixes:

* Fix Display app on website root feature @NicolasDorier

## 1.2.0

### Improvements:
* Migrate to Bootstrap5 (#2490) @dennisreimann
* Greenfield: Server Info: Support all currency codes for sync status (#2511) @kukks
* Greenfield: Add StoreId to Invoice model (#2592)  @kukks
* Greenfield: Change `enabledOnly` filter to `enabled` @kukks
* Self host PoS app default images (#2449) @dennisreimann
* Various UI Tweaks and improvements (#2558 #2562 #2568 #2572 #2606 #2608 #2615 #2627 #2628 #2649 #2645 #2673 #2646 #2647 #2745 #2746) @dstrukt @dennisreimann @woutersamaey @johanf85 @bolatovumar
* Notify users to use newer BTCPay Vault app if necessary @nicolasdorier
* Set lightning invoice fallback in QR code as uppercase (#2492) @bjarnemagnussen @Kukks
* Optimize payout database fetching @nicolasdorier
* Wallet Signing UI improvements (#2559) @dennisreimann
* Add payjoin to hot wallet setup and turn on by default (#2450) @dennisreimann
* Add permission code to API page (#2599)  @woutersamaey @dennisreimann
* Introduce Server paging for Payouts List (#2564) @kukks @dennisreimann
* Hide referer URL to hide our BTCPay Server URL (#2655) @woutersamaey
* Deeper accessibility for plugin system @kukks
* Add webhook delivery status indicator (#2679) @bolatovumar
* Auto-select store when creating a new invoice (#2680) @bolatovumar
* Save paymentRequestId in Metadata when creating invoice for Payment Request (#2644) @woutersamaey
* Support multiple file upload (#2705) @cypherbeerus
* Improve Dutch translation (https://github.com/btcpayserver/btcpayserver/commit/7ac83575d4c50e42f2ecc02c8bf80f66697b6d57)  @woutersamaey
* Improve Portuguese translation (https://github.com/btcpayserver/btcpayserver/commit/7ac83575d4c50e42f2ecc02c8bf80f66697b6d57)  rafaelpac
* Improve payment view (#2748) @dennisreimann @dstrukt
* Improve Wallet Send UI (#2750) @dennisreimann
* Show new store warning icon only if neither on-chain wallet nor LN is configured (#2760) @bolatovumar
* Update successful refund message (#2764) @cypherbeerus
* Fix translation on finnish, bulgarian, Kazath (fa91174b1a310e46a37e1862f2b9c263f5e26408, 10e3595a829052573a9918eacafabc6d10e03ea6 965beebc6624906a1f3127623576088dee23e9bf) @NicolasDorier

### New features:
* Greenfield: Delete User API (#2340) @bolatovumar @kukks
* Can create invoices without a specific amount: Top-up invoices (#2730 #2659) @NicolasDorier
* Greenfield: Add misc/permissions to document the hierarchical structure (#2654) @nicolasdorier
* Greenfield: Add "skip" and "limit" params for onchain txs API endpoint (#2688) @bolatovumar
* Greenfield: Add `CanModifyInvoices` permission (#2595) @kukks
* Greenfield: Add text search terms to an invoice (#2648) @NicolasDorier
* Greenfield: Add Get store Payment methods API (#2545) @kukks @bolatovumar
* GreenField: Add Generate Store OnChain Wallet API (#2708) @kukks
* Test Webhooks functionality (#2474) @bolatovumar
* Allow marking payout as paid manually (#2539) @Kukks
* Pull payments: Detect External OnChain Payouts (#2462) @Kukks
* Auto-detect language on payment page (#2552) @woutersamaey @Kukks
* Support spending to Taproot (#2718) @nicolasdorier
* Show Immature Balance in walletsend page (#2731 @732) @sageprogrammer @nicolasdorier
* Add hebrew translation for checkout (https://github.com/btcpayserver/btcpayserver/commit/7ac83575d4c50e42f2ecc02c8bf80f66697b6d57) @jonathanalevi
* Add korean translation for checkout (https://github.com/btcpayserver/btcpayserver/commit/7ac83575d4c50e42f2ecc02c8bf80f66697b6d57)  Saeyoung Kim

### Bug fixes:
* Fix issue with mysql migration and maxLength (#2541) @jkljajic
* Fix broken shopify links @kukks
* Fix bug with LN payment method API endpoint throwing 500 (#2567) @bolatovumar
* Fix various wording and typos @pavlenex @britttttk @Zaxounette Jimi Ford
* Fix visual bug with invoices search help text overlapping invoice action buttons (#2583) @bolatovumar
* Fix: Invoice Search Text crashes invoice creation when value is too long (#2675) @kukks
* Greenfield documentation fixes (#2657 #2674 #2681 #2598) @woutersamaey @bolatovumar
* Re-enable "Create" button for invoices on correct form input (#2694) @bolatovumar
* Fix: Payment Request status does not update on invoice marked events or when pr amount is changed (#2700) @kukks
* Properly clip taxIncluded and invoice's amount (#2724) @nicolasdorier
* Fix PoS bug on dark mode (#2743) @dennisreimann
* Remove support for payout to a Bitcoin Url (#2766) @NicolasDorier
* Fix: Support Clightning 0.10.1 @kukks

## 1.1.2

* Fix: Unable to activate shopify integration @Kukks

## 1.1.1

### Improvements:

* Update BC-UR bundle and support decoding hex format of wallet (#2505 #2499) @Kukks

### Bug fixes:

* During refund or payout, some payments issued from BTCPay were not properly detected. (#2513 #2518) @Kukks @NicolasDorier
* Fix payment button steps and validation range (#2506 #2503) @Kukks
* The local culture of the server could break some feature on BTCPay Server (#2512) @NicolasDorier
* Make sure unaccounted payments (double spent payments, or payjoin original transaction), are not accounted by the payment requests and crowdfund app @NicolasDorier
* Coinswitch page was not reflecting correctly in the side navigation @kukks
* Coinswitch showed as enabled when it was configured but disabled @kukks
* Lightning payment were not detected if `Only enable the payment method after user explicitly chooses it` was checked for the store @kukks

## 1.1.0

### Improvements:

* Improving navigation between files and storage services and rewording info text (#2272) @rockstardev
* UI: Header and navigation improvements (#2412 #2378) @dennisreimann @dstrukt
* Plugins will be disabled in the case of an unrecoverable runtime error caused by a plugin @Kukks
* UI: Improve Lightning setup page (#2348 #2477) @dennisreimann @dstrukt
* Greenfield: Provides unconf/conf balance, keypath + address + timestamp + confirmation count of utxos @Kukks
* Add `BTCPAY_TOR_SERVICES` configuration to expose tor services via the server settings. Useful for integration with self-hosted node such as Umbrel (#2388) @Kukks @junderw
* Payment methods can be toggled directly from the update store page, rather than inside the page of each payment method (#2469) @dennisreimann
* Start separation of Coinswitch feature and Shopify integration as plugins (#2384 #2390) @Kukks
* Greenfield: Ability to pass more query parameters to filter results of api/v1/invoices @SakerOmera
* Human friendly error if webhook or webhook delivery not found @NicolasDorier
* Add button to copy API key to clipboard (#2439) @bolatovumar

### New features:

* Support WebAuthN/FIDO2 as second factor @Kukks
* Can get a receive address in the wallet accepting Payjoin (without creating an invoice) @Kukks
* Can disable modification of SSH settings via the server settings to prevent escalation of privilege. (See #2468) @NicolasDorier
* Manual coin selection has a "confirmed utxo" filter @Kukks
* Greenfield: Can query fee rate @Kukks
* New setting for checkout: Ability to activate specific payment methods after the creation of the invoice @xpayserver @Kukks @rockstardev

### Bug fixes:

* Fix: Clicking on "Unreserve this address" was not properly reflected in the UI @Kukks
* Fix: Block explorer links for signet @kristapsk
* Fix: Typo in PoS cart view (#2428) @MaxHillebrand
* Allow accessing "misc/lang" endpoint with Greenfield auth schemes (#2471) @bolatovumar
* Greenfield: Fix typo of webhook type OrignalDeliveryId => OriginalDeliveryId @NicolasDorier
* If the posData property of invoice metadata was not a JObject, the invoice would crash @Kukks
* If a store was created via the Greenfield API, warning signs of unconfigured stores would not appear. (Fix #2434) @bolatovumar
* Do not crash if plugin folder mismatches plugin identifier @Kukks
* Fix notification count on mobile (#2483) @dennisreimann
* Fix: Passing invalid query parameters or route value in the Greenfield API should returns HTTP 422 + validation details rather than empty 400. @NicolasDorier
* Greenfield: Deleting a store in the server, should delete only webhooks of this store @NicolasDorier

### Miscellaneous

* Add user id in logs when somebody logs in. @NicolasDorier
* Fix: Json type in doc API @g33kme

## 1.0.7.2

Small release fixing bugs introduced in 1.0.7.1:

### Bug fixes:

* The date in invoice page were not showing anymore the browser date time, but the server date time. (@NicolasDorier)
* Apps on root where not working anymore, redirecting to login page rather than showing the app (see #2414) (@bolatovumar)

## 1.0.7.1

### Improvements:

* Add user email search/sort @bolatovumar
* Fix pay button link preview (see #2396) @bumbummen99
* Change display date format on view pull payments (see #2339) @AlexGidge
* Update form required input styling (see #2373) @bolatovumar
* Order file uploaded list by descending timestamp (#2273) @bolatovumar
* Remove misleading title from hint icon @dennisreimann
* Make dates/timespan swagger docs more clear (#2399) @Kukks
* Add rate limiter for forgotpassword @NicolasDorier
* Upgrade Boostrap to v4.6 and jquery to 3.6.0 @dennisreimann
* Use better PRNG for payjoin input selection @NicolasDorier
* Decrease authentication cookie timeout after password change from 30min to 5min @NicolasDorier
* Use secure/http-only cookies for preferences @NicolasDorier

### Bug fixes:

* Ensure submitting empty currency does not break update PoS page (#2376) @bolatovumar
* Fix point of sale item newline break (#2366) @Kukks
* Validate filename in file upload endpoints @NicolasDorier
* Turn off autocomplete for BIP39 Seed or HD private key inputs @nosovk
* Fix payment request template body/page height and footer style @Patrick

## 1.0.7.0

### Features:

* New Wallet Setup UI (see #2164, #2296) @dennisreimann @dstrukt
* Greenfield: New on-chain wallet API @Kukks
* Greenfield: Ability to configure store's lightning payment methods @Kukks
* Allow an invoice to be marked invalid/complete even from the `new` state @Kukks
* Point of Sale and Crowdfund: Allow custom buy button text (see #2299) @dennisreimann
* Specter wallet file import (see #2252) @dennisreimann

### Improvements:

* Reenabling uppercase BECH32 in QR codes (see #2110) @rockstardev
* If a store is set to internal node, use "Internal Node" as connection string rather than the actual connection string. @NicolasDorier
* Improve Policies options UX in server settings (see #2307) @dstrukt @dennisreimann
* Fix view payment request loading spinner alignment @bumbummen99
* Fix cart pay button loading spinner vertical alignment @bumbummen99
* Invoices list: Remove icon indicator for onchain (see #2240) @dennisreimann
* Login: Improve tab navigation for input fields (see #2258) @dennisreimann

### Bug fixes:

* Hovering the mouse pointer on invoice logs row would make them unreadable @bolatovumar
* Remove exchange rates that lost support in Coingecko @NicolasDorier
* Get invoice in greenfield was crashing if invoiceId did not exist @NicolasDorier
* Getting a file from the storage service which did not exist would return http 500 instead of 404 @NicolasDorier
* Fix direct URL for local storage with custom root path #2318 @bolatovumar
* The pay button would not show up properly on some websites @bolatovumar
* Profile email change should check email's availability @NicolasDorier
* Fixed mysql/sqlite support @ketominer
* Checkout: Fix scan/copy tab sizes with varying content (see #2264) @dennisreimann
* Greenfield: Lightning API would return HTTP 500 if store owner did not set the connection string @dennisreimann
* Point of Sale: The custom price was not properly working (see #2248) @bolatovumar

## 1.0.6.8

This release is trying some improvement to decrease the chances of being falsy flagged by Google Safe Browsing.

* Remove Tor URL from login page (useless now thanks to the url bar link) @dennisreimann
* Remove allowtransparency from checkout overlay @dennisreimann
* Remove clipboard code from the login page (was used to copy the tor url) @dennisreimann
* Rename some pages from PascalCase to lowercase. (Register => register, Login => login) @dennisreimann

## 1.0.6.7

### Bug fixes:

* Reverted the new Greenfield API: Can configure lightning payment methods @NicolasDorier

## 1.0.6.6

### Bug fixes:

* Load correct connection string when using SQLite @Kukks
* Greenfeld API: Invoice Metadata update was not updating @saliehendricks
* Prevent access to wallet pags if wallet not set @dennisreimann

### New features

* Greenfield API: Can configure lightning payment methods @Kukks

## 1.0.6.5:

### Improvements:

* Support a subset of output descriptor in the wallet setup @Kukks
* Improved styling of the notification dropdown (see #2167) @bolatovumar @dennisreimann
* API keys and server's url can be shown as QR Code to facilitate pairing @Kukks
* Greenfield API: Add `DefaultPaymentMethod` to the store's settings @Kukks
* Greenfield API: Can configure on-chain payment methods @Kukks @NicolasDorier
* UI Improvements (see this [commit list](https://github.com/btcpayserver/btcpayserver/pull/2151/commits)) @dennisreimann

### Bug fixes:

* Always normalize the invoice's currency in uppercase @NicolasDorier
* If a label on a wallet's transaction does not have color, it should still show it @NicolasDorier
* Do not include Tor Location header when querying the modal checkout (see #2180) @Kukks
* Webhooks should not be randomly deleted anymore. @NicolasDorier
* Fix header not showing properly after login to BTCPay Server (see #2155) @dennisreimann
* Bug: Searching invoices was timing out if there was too much invoices @rockstardev @Kukks

### Miscellaneous:

* Removing the old text search engine (DBreeze) @rockstardev @Kukks
* Add doc for asking permissions to BTCPayServer see [link](docs/greenfield-authorization.md). @Kukks

## 1.0.6.4:

### Bug fixes:

* Fix coin selection label filter (@Kukks)
* Greenfield: Fix behaviour after first admin signup (see #2150) @dennisreimann
* Greenfield: If invoice is not found, error 404 should be returned rather than a crash @dennisreimann
* Attempt to fix sometimes broken Mark as Seen button @NicolasDorier

### Improvements

* Improve the invoice details view (see #2144) @dennisreimann

### Miscellaneous

* API Keys: Add usage examples link to docs @dennisreimann

## 1.0.6.3:

### New features

* Greenfield API: Can update invoice metadata @Kukks
* Greenfield API: User notifications API @Kukks
* Greenfield API: Can specify the preferred language when creating an invoice @NicolasDorier
* Greenfield API: Can specify the URL to redirect customer to when he paid when creating an invoice @NicolasDorier
* Greenfield API: Expose the `checkoutLink` of the created invoice, where you need to redirect your customer to pay in BTC @NicolasDorier
* Add a `Mark all as seen` button to the notification dropdown @bolatovumar
* Support of Armenian language in checkout page. Thanks to Mash Mashok
* Add ability to add custom CSS to pull payments @bolatovumar
* Introduce some basic spam protection for hosts with open registration (see #2106) @Kukks


### Improvements

* Hide pagination & page size when not necessary (#2122) @dennisreimann @dstrukt
* Document in `/docs` miscellaneous features of BTCPay (such as optional arguments of the checkout page) @NicolasDorier
* UI: Improve mobile store setup view @dennisreimann @dstrukt
* Improve U2F support, should leverage OS support and now work properly on mobile Safari (See #2086) @dennisreimann
* Improve how new label picked their color (See #2072) @bolatovumar
* Improve the design of transaction's label dropdown to fix display issue when there are too many (see #2078) @bolatovumar

### Bug fixes:

* Ensure campaign status is shown correctly in minimal crowdfund app (#2062) @bolatovumar
* Can remove automatic labels from invoices @NicolasDorier
* Fix Pay Button Link preview when app mode chosen (#2115) @Kukks
* If the user was not admin, the API Keys page was ignoring some of the checked permissions @NicolasDorier
* Greenfield API: If invoice creation failed for some reason, BTCPay would give a HTTP 500 error without details helping the user. @NicolasDorier
* Fix performance issue: Some invoice queries were causing a full table scan on all invoices rather than using an index. @NicolasDorier
* Fix: Importing an incorrect wallet from BlueWallet was crashing (#2098) @Kukks
* Fix classic theme for payment requests (Fix #2084) @dennisreimann

### Miscellaneous:

* Removing the bitpay invoice translator @NicolasDorier
* Improve the documentation of API Keys page @NicolasDorier
* Fix doc for create invoice request's metadata @NicolasDorier
* Fix docs for pull payments @Kukks

## 1.0.6.2:

*  Reverting uppercasing of Bech32 addresses in QR code (@Rockstardev)

It turns out this is not compatible with every wallets.

## 1.0.6.1:

### Bug fixes:

* The sync popup when the nodes are synching was not showing up (@Kukks)

## 1.0.6.0:

### Important security fix

* Due to a privacy leak vulnerability, users of the payment button are strongly encouraged to update as soon as possible.

### New features

* Add QR code scan/show for PSBT  + Import wallet via QR [spec](https://github.com/BlockchainCommons/Research/blob/master/papers/bcr-2020-005-ur.md) (supported by Cobo vault / Blue wallet) (#1931)
* Checkout experience: Unified QR Code for on-chain and offchain payment (ref #2060) (@rockstardev)
* Greenfield: Clean webhook API github-like (ref #2058) (@NicolasDorier @Kukks)
* Greenfield: Can query invoice payment data (@Kukks)
* Allow users to select block explorers from a list or specify their own URL  (@Kukks)
* Allow disabling live notifications globally and disabling specific notifications per user (ref #1991) (@Kukks)
* Allow custom redirect_url for PoS (ref #1924) (@mariodian)
* A new experimental plugin system (@Kukks)

### Improvements

* UI: Make store setup more intuitive (ref #2011) (@dennisreimann @dstrukt)
* UI: Improve payment request design (ref #2011) (@dennisreimann @dstrukt) (ref #2011) (@dennisreimann @dstrukt)
* UI: Improve pull payments design (ref #2011) (@dennisreimann @dstrukt)
* UI: Improvement of the modal checkout overlay  (see [this comment](https://github.com/btcpayserver/btcpayserver/pull/1930#issuecomment-701298441)) (@dennisreimann)
* BTCPay Server vault operations can now be retried without having to refresh the page (@NicolasDorier)
* UX: Warning and hint system for stores not completely set up (@dennisreimann @rockstardev)
* Greenfield (Breaking change): Invoice state renamed `Confirmed/Complete` to `Settled`. (@NicolasDorier)
* Greenfield (Breaking change): Invoice state renamed `Paid` to `Processing`. (@NicolasDorier)
* Breaking change: Remove SQLite as the default database option (@Kukks)
* UI: Make sure transaction labels display correctly when there are many (ref #2076) (@bolatovumar)
* UI: Properly center payment button content (@bolatovumar)
* UI: Improvement of the lightning node info view (ref #2066) (@dennisreimann)
* Share the link of a pay button so one can embed in a QR code (fix #635) (@Kukks)
* Checkout experience: Make QR codes with bech32 uppercase again (@rockstardev)
* Add warning if the merchant setup invoice confirmation to zero conf (@bolatovumar)
* Adds a warning to configure the e-mail server before "Requires a confirmation mail for registering" checkbox can be checked if e-mail server is not configured. (@bolatovumar)
* Payment requests: Partially paid invoices are reused for future payments in payment requests. (@NicolasDorier)
* API Keys UI: Properly align form items (@dennisreimann)
* Wallets: By default, created PSBT were including previous transactions. Some hardware wallets ended up returning timeouts, so we reverted this decision. (@NicolasDorier)

### Bug fixes:

* Fix payment button page title (ref #1952) (@sgracia13)
* Do not log the database connection string (@Kukks)
* Payjoin: Use base64 instead of hex for BIP78 (fix #1984) (@Kukks)
* If a password fail to be reset by mail, show proper error (fix #1986) (@NicolasDorier)
* Email was not included in the invoice text search (@Kukks)
* Greenfield: The create invoice route should not sending back generic errors if it fails (@dennisreimann)
* Fix-up links which were ignoring custom root path (@bolatovumar)
* Greenfield: Opening a channel with lightning was not working properly (ref #2054) (@dennisreimann)
* Docs: Create invoice route was referencing the wrong type in the doc (@dennisreimann)
* Payment Request user input rounding issue (ref #2014) (@Kukks)
* In store settings, the create new token button was returning an error (@NicolasDorier)
* Wallet: When clicking on the app's label of a transaction, an error 404 occured (@Kukks)
* Checkout experience: If coinswitch was activated, the altcoin tab was missing (@Kukks)
* If Email verification is turned off but you requested a forgot password form, it would ignore the request internally. (@Kukks)
* Docs: Fix swagger format for dates (@Kukks)
* Payjoin: Do not include maxadditionalfeecontribution if there is no change. (ref #2007) (@NicolasDorier)
* Checkout: If an invoice accepting lightning payments was partially paid, the payment of the new lightning invoice was buggy. (@Kukks)

## 1.0.5.9:

### Bug fixes:

* If there was too many pending invoice, postgres would be overwhelmed and freeze some requests (Igor Rylko)
* Emails were not included in the text search anymore @Kukks
* Payjoin: Do not include maxadditionalfeecontribution if there is no change. @NicolasDorier

## 1.0.5.8:

### Bug fixes:

* Fix payjoin client implementation (was sending hex instead of base64) @Kukks
* Fix: The send wallet, by default, should not include the previous transaction (timeouts issue with some hardware wallets) @NicolasDorier
* Do not log the database connection string @Kukks
* If a password fail to be reset by mail, show proper error @NicolasDorier
* When you map a specific domain to an app, when there's no app created there's a blank page @Kukks

### Bug fixes:

* Mark Shopify orders paid on invoice payment confirmed @rockstardev
* Fix: notification of new BTCPay Server not showing properly @rockstardev
* Fix: When collapsed, the sync window blocks the version text in the footer #1941 @Kukks
* Fix: Not possible to delete a user if U2F is enabled. @Kukks
* Fix onion location not always working #1947 @Kukks
* Fix invoice exception status not displaying in list #1963 @Kukks
* Fix: Is administrator checkbox does not work on create user page @NicolasDorier

## 1.0.5.7:

### Bug fixes:

* Mark Shopify orders paid on invoice payment confirmed @rockstardev
* Fix: notification of new BTCPay Server not showing properly @rockstardev
* Fix: When collapsed, the sync window blocks the version text in the footer #1941 @Kukks
* Fix: Not possible to delete a user if U2F is enabled. @Kukks
* Fix onion location not always working #1947 @Kukks
* Fix invoice exception status not displaying in list #1963 @Kukks
* Fix: Is administrator checkbox does not work on create user page @NicolasDorier

### Improvements:

* Add specter desktop to the list of Bitcoin RPC compatible wallet @NicolasDorier
* If some operation using BTCPay Server Vault fails, add a retry button so the user does not have to refresh the page. #1937 @NicolasDorier
* Do not show password in clear text in email configuration (Fix #1790) @NicolasDorier
* Showing CheckForNewVersions checkbox only if BTCPAY_UPDATEURL is set @rockstardev
* Add Created date to user, add verified column in list and make user list use same model as modern lists @Kukks
* Do not overlap the footer. Also removed the underline for the toggle button in chrome. Fixes #1946 @dennisreimann
* Improve notifications dropdown #1961 @dennisreimann

### Altcoins

* Fix: DOGE could be trapped, due to our sanity check of absurdly high fee of "1 DOGE". @NicolasDorier

## 1.0.5.6:

### New features:

* Shopify support @rockstardev @Kukks
* Can enable/disable any payment method based on the amount of the invoice #1871 @xpayserver
* New Invoice API in Greenfield (Still incomplete, more for next release) @Kukks @NicolasDorier
* A new light view more adapted for Point of Sale @mariodian
* Allows administrator to invite new users via link and email @Kukks
* New labels in the wallet for payment requests, apps, and improvement of the payout label @Kukks
* Allows entry in wallet send via fiat #1891 @Kukks
* Allows partial invoice refund #1882 @Kukks
* In the Request API key flow, let the user be redirected to the original website #1800 @Kukks @dennisreimann ([more info](https://docs.btcpayserver.org/API/Greenfield/v1/#tag/Authorization))
* Invoice logs now show their severity #1681 @Kukks (see https://i.imgur.com/eyMO9M3.png)
* Add store sort (#1861) @bolatovumar

### Improvements:

* Update PSBT and PSBT sent to Hardware wallet will include `non_witness_utxo` by default, when possible, to match Bitcoin Core 0.20.1 behavior. @NicolasDorier
* Adjust invoice badge styling (#1906) @bolatovumar
* Invoice notification email improvements (#1875) @dennisreimann
* Improvement of the UX flow for requesting an API Key of a BTCPay Server user (#1898) @dennisreimann
* Don't send notification email for expired invoices @dennisreimann
* Greenfield API: Add `Roles` property to the user data. @dennisreimann
* Remove Changelly integration @Kukks
* Better wording in transaction list page #1887 @maltokyo
* Fix alerts text break. #1865 @bolatovumar
* Remove Tor link from navbar @NicolasDorier
* Improve invoices list view #1815 @dennisreimann
* Improve sync progress dialog #1929 @Kukks
* Show index of payment address for onchain payments @Kukks

### Bug fixes:
* When an invoice is partially paid on-chain and allow off-chain, a new lightning network invoice should be created for the remainder of the payment. @Kukks
* Changing the inventory of a PoS item was not working properly (@mariodian)
* Greenfield API: The internal lightning API was returning error 403, even when used as an administrator (@Kukks)
* Using lightning charge as lightning network invoice provider over HTTP was not working properly @bolatovumar
* Fix: If the hot wallet failed to sign a PSBT, should not show a blank page crash (@NicolasDorier)
* Fix bug: The wallet was sending only round amount of sat per byte (@NicolasDorier)
* "Attempt MySql Fix" #1856 @Kukks
* Fix HitBTC rate provider again @NicolasDorier

### Altcoin build
* MonetaryUnit support (MUE) @sotblad
* ETH/ERC20 support @xpayserver
* Fix monero crash #1883 @Kukks

## 1.0.5.5:

### Improvements
* UI: Improve mobile login views (#1833 @DennisReimann)
* Pull payments claim & payout notification rewording (#1825 @Zaxounette)
* Do not load webfonts from google font server, serve locally (@DennisReimann)

### Bug fixes
* Fix some crashes when switching from Altcoins edition to Bitcoin-Only. (@Kukks @NicolasDorier)
* Fix invoices CSV Export formatting introduced in 1.0.5.4 (@NicolasDorier)
* UI: Fix custom-select glitch (#1822 @DennisReimann)
* Fix crash with hitbtc rate provider (@NicolasDorier)

## 1.0.5.4:

### New features and improvements
* BTCPayServer has now two different build Bitcoin-Only and Altcoins. See more [in our blog post](https://blog.btcpayserver.org/btcpay-server-1-0-5-4) (@xpayserver)
* Wallet UI improvement #1763 @dennisreimann
* Improve pull payment view #1764 @dennisreimann
* Login/Register view UI improvements #1752 @dennisreimann
* Manage store UI improvements #1761 @dennisreimann
* Improve the UX when creating a new seed #1745 @dennisreimann
* Allow selection of all notifications at once in notification list #1751 @bolatovumar
* Add filtering to Payment Requests @rockstardev
* Last filter used in payment requests and invoice list are now saved in user's preferences (cookie) #1775 #1498 @rockstardev
* Notification when new version of btcpayserver is available. $1420 @rockstardev
* Can sort apps list by store name, name or app type #1753 @bolatovumar
* Improve query performance when listing invoices @NicolasDorier
* Add margin to Delete store #1773 @bolatovumar
* Add pagination to wallet's transaction page #1772 @bolatovumar
* Improve VSCode user development experience #1769 @msafi
* Fix error message positioning in PoS #1759 @bolatovumar
* Fix swagger doc for approve payout @NicolasDorier
* Use BTCPay doc for RBF explanation tooltip @britttttk
* Allow mass archiving of invoices #1742 @bolatovumar
* Improve 2FA UI #1741 @dennisreimann
* .gitignore .DStore @Eskyee
* Allow RPC access in services when the node is synching @NicolasDorier

### Bug fixes
* Fix: In the PoS app, embedded CSS was ignored. @NicolasDorier
* Fix error when modifying user who does not have admin right. #1793 @NicolasDorier
* Fix null instance on invoice when using paymentCurrencies #1766 @Kukks
* Fix: Sluggish scrolling in pages having a rich text editor @dennisreimann
* Fix: Crash in payment request if there is several invoice in "new" state @Kukks
* Fix: Crowdfund app doesn't count old invoices. It was only invoices created after enabling the option. @Kukks

### Security fixes
Those are low risk injection vulnerabilities.
* Prevent script injection via X-Forwarded-For (reported by @benichmt1) @NicolasDorier
* Prevent script injection via the csv invoice export (reported by @benichmt1) @NicolasDorier

### Altcoins

* BTCPay Server build is Bitcoin Only by default. If you are developer and wants to work on the altcoins build, please read [the documentation](https://github.com/btcpayserver/btcpayserver/blob/master/docs/maintainers/local-development.md).
* Show sync progress for monero and show amount of monero payment #1729 @xpayserver

## 1.0.5.3:

### Bug fixes
* Payouts list incorrectly filtered if more than two pull payments (@arc3x)
* Make it possible to refund invoice in the invalid state (@NicolasDorier)
* Sane error message from the server if Basic authentication is not properly encoded in base64 (@Kukks)
* Fix typos in pull payments (@Zaxounette)

### New features and improvements
* Add download PSBT button in the PSBT's screen of the wallet (@Kukks)
* Upload PSBT button now support both, a file with base64 PSBT in it, or the raw bytes (@Kukks)
* Make payjoin works with hardware wallets, need latest release of BTCPayServer Vault (@Kukks)
* Better design for 2FA config screens (@Kukks #1735)
* Enable CORS on greenfield API (@Kukks)
* UI cleanup in the account section (@dennisreimann see #1721)
* Improve information structure in the store's lightning page (@dennisreimann see #1706)
* Various code cleanup (@rockstardev)
* Set noindex, nofollow on the payment request page and pull payment page (@RiccardoMasutti)
* Improve "Send" screen address field UX (@bolatovumar #1723)
* Fix appearance of table in pull payments page (@bolatovumar #1732 and #1733)
* Improve service settings,  email settings, improve users list, U2F, 2FA, login view and maintenance page (@dennisreimann #1727)
* Update translation for Deutsch and አማርኛ (Peter Battermann and @lbtil)


## 1.0.5.2:

### Bug fixes
* Do not include the Onion-Location header for custom domains mapping (@NicolasDorier)
* Fix warning message when using SQLite (@NicolasDorier)
* Create store could be called with a scoped store's modify apikey (@NicolasDorier)
* Crowdfunding app used with a custom domain were showing blank page (@NicolasDorier)

## 1.0.5.1:

### Bug fixes
* Point of sales app used with a custom domain were showing blank page (@NicolasDorier)

## 1.0.5.0:

### New Features and improvements
* Add Notifications feature (@r0ckstardev)
* Add Pull Payments feature (@NicolasDorier)
* Add Refund feature (@NicolasDorier
* Allow invoice and payment requests to be archived (hide from list) (@Kukks)
* Improve fee selection UI in wallet send screen (@Kukks)
* Show warning when enabling Payjoin but supported payment methods are not using a hot wallet (@Kukks)
* Rebuild POS and Crowdfund App Item/Perk editor UI and fix any issues (@Kukks)
* Adjust Payjoin to the new specification outlined in BIP78 (@NicolasDorier)
* Allow opening the BTCPay wallet natively when clicking a Bitcoin payment link (BIP21)
* Add Server Info GreenField API (@dennisreimann)
* Add Payment Requests GreenField API (@Kukks @NicolasDorier)
* Support specifying payment method through apps per item/perk (@Kukks)
* Allow setting private route hints for LND invoices (@r0ckstardev)
* Expand GreenField Store API to have more store properties (@Kukks @NicolasDorier)
* Make GreenField local docs require authentication (@Kukks)
* Privacy enhancement: Randomize wallet transaction fingerprint. (@NicolasDorier)
* Randomize RBF support in BTCPay wallet by default for privacy (@NicolasDorier)
* Add support for Cobo Vault wallet file import (@Kukks)
* Add support for Wasabi wallet file import (@Kukks)
* Split POS app cart and static and support both simultaneously (@dennisreimann)
* Add Cross-Implementation Lightning Node GreenField API (@Kukks @NicolasDorier)
* Make GreenField responses and JSON properties consistent (@Kukks @NicolasDorier)
* Add Tor Onion-Location HTTP header (@dennisreimann)
* Rename form items in Wallet Send UI (@pavlenex)
* Add ThunderHub integration (@NicolasDorier)
* Add option to attempt to create PSBT with full transaction for inputs to sign for Trezor (@Kukks)
### Bug fixes

* Do not auto-complete generate wallet form (@Kukks)
* Make sure copied notification is positioned correctly on checkout (@chewsta)
* Fix broken documentation links (@Kukks @dennisreimann @jad0c @Eskyee @pavlenex)
* Fix POS app item display issues (@bolatovumar)
* Fix Invoice checkout modal close button theme issues (@bolatovumar)
* Fix display of replaced transactions in invoice list (@NicolasDorier)
* Support BitPay invoice creation property "paymentCurrencies" (@Kukks)
* Update lightning support warning text (@janoside)
* Fix issue with payment requests not expiring (@Kukks)
* Fix broken Bootstrap theme generator link (@Kukks)
* Use proper Bitcoin symbol (₿) in UI instead of "BTC" (@Kukks)
* Ensure you can only sign with hot wallet if you created the hot wallet via seed (@NicolasDorier)
* Respect JsonResponse option in payment button endpoint even for failures (@Kukks)
* Opt out of dotnet telemetry in Docker containers (@Kukks)
* Fix issue with POS app if button text had special formatting (@Kukks)
* Autofocus 2FA-code input on page load (@dennisreimann)
* Add Orderid to BitPay IPN format (@Kukks)
* Require Owner role to the store for modifying store via Greenfield (@NicolasDorier)
* Fix css styling classes (@woutersamaey)
* Fix checkout high width resolution styling issues (@dennisreimann)
* Fix zpub electrum import (@gruve-p)
## 1.0.4.4:

### New Feature

* Allow user to select different fee rate based on expected confirmation time (@NicolasDorier)

### Bug fixes

* Fix QR Code on dark theme by adding some white margin around it (@chewsta)
* Make sure wallet support decimal fee ... again. (@NicolasDorier)

## 1.0.4.3:

### New features

* If you use a hot wallet, you can retrieve the seed in wallet settings / Other actions / View seed (@kukks)
* Add top Label filter (@kukks)
* As a sender, payjoin transaction are tagged in the wallet (@kukks)

### Bug fixes

* The wallet now discourage fee sniping (increase privacy by mimicking wallets like bitcoin core) (@NicolasDorier)
* Payjoin receiver fix: The receiver's inputs sequence must be the same as the sender's inputs' sequence (@NicolasDorier, reported by @waxwing)
* The wallet do not round fee rate to the nearest integer. (@NicolasDorier)
* Invoice row should not cut off the "AM/PM" part of the date (@r0ckstardev)
* Ensure dropdown in checkout page does not overflow (@bolatovumar)
* Fix decimal points shown in Checkout UI based on currency ( always showed btc decimal precision before) (@kukks #1529)
* fix label link inconsistency (@kukks)
* Fix payjoin detection in checkout UI (@kukks)

### Altcoins
* For liquid, fix decimal precision issue in the wallet (@kukks)
* For liquid, the transactions in a wallet of a specific asset should only show transactions specific to this asset (@kukks)

### Language
* Update portuguese strings (@BitcoinHeiro)

## 1.0.4.2

### New feature and improvements
* Auto labelling of wallet transactions, for now three labels "invoice", "pj-exposed", "payjoin" (@kukks)
* Checkout dark theme improvements (@dennisreimann #1508)
* Show warning when create a hot wallet when you are not admin of the server (@kukks)
* In store settings, shows "Not set" if a derivation scheme is not set. If it is set, always show the last few letters of the derivation scheme. (@kukks)
* Do not show lightning network configuration for Liquid assets. (@kukks)
* Better UTXO selection for payjoin receiver (@kukks #1470)
* Payjoin: But the automatic broadcast of original transaction from 1 minute to 2 minutes. (to give more time to sign with a hardware wallet)
* Greenfield: Expose an health check endpoint without authentication (@dennisreimann)
* Greenfield: Very primitive create/read/update/delete store endpoints (@kukks)

### Bug fixes
* With LND above 0.9, invoices were immediately transitioning as partially paid. (@r0ckstardev)
* Successful payjoin in P2SH-P2WPKH would result in overpaid invoice (@kukks)
* If payjoin sender is sending the PSBT in hex format, we should send back the proposal in hex format (@kukks)
* Payment request were redirecting to non-existing (404) URL after payment (@kukks)
* Incorrect derivation scheme in generate wallet were giving an error 500 instead of proper error message (@kukks)
* When pasting a BIP21 when using coin selection, it would throw an error. (@kukks)
* In the Wallet Send page, remove a JS script reference which does not exist anymore. (@kukks)
* Fix LCAD logo (@dennisreimann)
* Fix dark theme contrast for Payment Requests (@bolatovumar and @dennisreimann #1488)
* Fix MySql supports details (@ketominer)
* In dark theme, the pay button was rendering BTCPAY text in black. (@dennisreimann #1517)

### Miscalleneous
* Refactor CSS to be in line with [the new design system](https://design.btcpayserver.org/views/bootstrap/) (@dennisreimann)
* Tests utilities: Fix docker-lightning-cli scripts
* Improve static asset caching (@dennisreimann)
* New invoice checkout languages added:**
  * Bulgarian (Bulgaria) (bg_BG) @doynovbps
  * Danish (Denmark) (da_DK) @Berlelund
  * Norwegian (no) [@devenia](https://www.transifex.com/user/profile/devenia/)
  * Persian (fa) [@firildakh](https://www.transifex.com/user/profile/firildakh/)
  * Romanian (ro) [@BTCfactura](https://www.transifex.com/user/profile/BTCfactura/)
  * Slovak (Slovakia) (sk_SK) [@MSedivy](https://www.transifex.com/user/profile/MSedivy/)
  * Zulu (zu) [@kpangako](https://www.transifex.com/user/profile/kpangako/)
* Updated translation for checkout invoice:**
  * Arabic (Ar) @kemoantemo
  * Bosnian (Bosnia and Herzegovina) (bs_BA) @Ruxiol
  * Danish (Denmark) (da_DK) @Berlelund
  * German (Germany) (de_DE)[@andhans](https://x.com/andhans_jail)
  * Greek (Greece) (el_GR) @kaloudis
  * Spanish (Spain) (es_ES) @RzeroD
  * Hindi(hi) @blockbitmedia
  * Indonesian (id) @anditto
  * Polish (pl) [@kodxana](https://www.transifex.com/user/profile/kodxana/)
  * Portuguese (Pt_pt) [MarcosMe](@https://www.transifex.com/user/profile/MarcosMe/)
  * Turkish (tr) [efecini](https://www.transifex.com/user/profile/efecini/)


## 1.0.4.1

### Bug fixes
* Payjoin not working correctly for P2SH-P2WPKH merchants. @kukks

* Clicking on the balance amount on send wallet, was not checking "Substract fees" automatically @kukks

## 1.0.4.0

Since this release is substantial, we invite your to read our [blog post](https://blog.btcpayserver.org/btcpay-server-1-0-4-0/) as well.

### Bug fixes
* Better RBF and Double spend handling
    * Fix: Bumping an invoice payment would sometimes add to the customer Network fee.
    * Fix: A double spent transaction would sometimes show as never confirming in the invoice details instead of showing as double spent
* Fix: do not allow 0 amount invoices in crowdfund or payment requests
* Fix: Make 0 amount invoices marked as paid instantly
* Fix: Payment request clone button would throw an error
* Fix: Could not remove a user if the user was using the storage file feature
* Make sure sponsor logos show up nicely on all screen sizes
* UI Fixes
    * Replace `Paid summary` by `Invoice Summary` in the invoice preview of the invoice list page
    * Center supporter logos on the 404 error page
    * When creating a new hotwallet, do not ask for the address confirmation step


### Features
* Payjoin support for stores (Receiving)
* Payjoin support in the internal wallet (Sending)
* Coin Selection feature in the internal wallet
* Direct integration to Bitflyer rate provider
* Allow generation of new address in Wallet Receive page, even if the current one still not used.
* New invoice default theme
* New invoice dark theme
* New site default theme
* New site dark theme
* Camera QR Code scanner for Wallet
* In the invoice checkout, ability to copy the BIP21 payment string
* Add additional server policy for hot wallet RPC import

### Greenfield API
* Greenfield API Permissions rework for API Keys & Basic Auth support
   * Granular permissions
   * Endpoint for creating a new user
   * Endpoint for creating API Keys
   * More details in the documentation
* Greenfield API C# Client

### Altcoins

* Decimal precision for Liquid assets fixes
* Add L-CAD support for Liquid
* Monero stability fixes

## Thanks to contributors

* binarydreaming
* britttttkelly
* dennisreimann
* francispoulios
* joerlop
* mbomb1231
* mikewchan
* mrkukks
* nicolasdorier
* pavlenex
* rockstardev
* bolatovumar
* vswee
