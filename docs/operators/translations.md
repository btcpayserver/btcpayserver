<a id="using-btcpay-translation-feature-to-localize-your-btcpay-server-instance"></a>

# Backend translations

Server administrators can select a server-wide language for the BTCPay Server
interface. This affects the backend and shared account pages, including sign-in
pages. Customer-facing pages, including invoice checkout, use the store's
**Storefront language** setting.

Missing translations use built-in English and plugin defaults. Local corrections
to English do not affect other dictionaries. Not every interface string is
translatable, and new releases can introduce untranslated text.

Open **Server Settings > Translations** to manage the installed and available
languages. This page requires server-administrator permission.

## Language packs

Community language packs provide maintained translations without requiring a
server administrator to translate every string.

1. Find the language under **Available to install** and select **Install**.
2. After installation, find it under **Installed languages** and select
   **Select**.
3. Confirm that the language has the **In use** badge and review important
   pages for accuracy.

Selecting a language applies it immediately across the server interface. The
same selection is available as **Backend's language** under **Server Settings >
Policies**.

BTCPay Server fetches the language-pack manifest and files from the
[`btcpayserver-translator`](https://github.com/btcpayserver/btcpayserver-translator)
repository. The server needs outbound HTTPS access to
`raw.githubusercontent.com` to discover, install, and update packs. If that
service is unavailable, the page shows installed languages but cannot list the
available packs.

Some packs only translate the checkout page. Installing one for the server
interface leaves most pages in English. Volunteers who want to complete these
languages are welcome, see the contributor guide linked at the end of this page.

## User and store languages

The server language is only the default. Each user can pick their own language
for the administration pages with **User Language** on their account page.

Store owners can set the language of their public pages, including invoice
checkout, Point of Sale, Crowdfund and payment request pages, with
**Storefront language** under **Store Settings > General**.

Both lists only show languages installed on this server, so install a pack first
if the one you need is missing.

## Local corrections

To correct an installed language, select **Edit** in its **Actions** column under
**Installed languages**:

1. Find the source string's key in the **Translations** tab. This shows original
   translations, including defaults, without local overrides.
2. Switch to **Overrides** and add that key with the corrected text. This tab
   contains only local corrections and additional strings, not the whole dictionary.
3. Select **Save**. Corrections apply wherever that dictionary is selected on this
   server, including existing account and store selections. Nobody needs to select
   a different language.

Language-pack originals are read-only, as are built-in English and file-loaded
originals. Pack and file updates preserve their overrides. To reset a correction,
remove its entry, clear its value, or set it equal to the original and save.

For community packs, **Contribute on GitHub** opens the pack's source file so you
can share generally useful corrections with everyone.

![Local translation overrides](./img/Translations/08_Translation_overrides.png)

## Translating BTCPay Server

Create a custom translation when a community pack is unavailable:

1. Select **Create**.
2. Enter a name and, optionally, a language code and text direction. Defaults
   are `en` and left-to-right.
3. Select **Create**, then edit the original JSON in **Translations**.
4. Save the translation and select it from the installed-language list.

Custom dictionaries start with built-in defaults. Their original strings,
language metadata, and overrides are editable.
**Save** saves both JSON tabs and metadata together; invalid JSON prevents all changes.

The editor stores source strings as keys and translated strings as values:

```json
{
  "Add Role": "Translated text"
}
```

Preserve placeholders such as `{0}` and `{1}`, intentional HTML, and valid JSON
escaping. Invalid JSON produces a syntax error.

## Updating and removing translations

An **Update** action appears when an installed community pack has changed
upstream. Review important workflows after updating because wording and
available source strings can change between releases. Overrides remain active
until explicitly reset, even if an update supplies the same text; redundant
overrides are removed on the next editor save, not during updates.

You cannot uninstall the server-wide selected translation. Select another server
language first. Uninstalling also permanently deletes its local overrides;
reinstalling starts without them.

## Tips for effective translations

- Keep terminology consistent across related pages and actions.
- Review placeholders and markup in context instead of translating only the
  surrounding words.
- Test sign-in, navigation, store administration, and server administration
  after a substantial change.
- Review custom translations after BTCPay Server updates because new interface
  strings may appear in English.
- Contribute generally useful work to
  [`btcpayserver-translator`](https://github.com/btcpayserver/btcpayserver-translator)
    so other operators can install it as a community pack. The
  [translation guide](https://docs.btcpayserver.org/Contribute/Translate/)
  explains how.
