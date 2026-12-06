using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BTCPayServer.Data.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261126065239_BackfillLanguagePackCodes")]
public class BackfillLanguagePackCodes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Published pack names and codes, including all historical manifest names:
        // https://github.com/btcpayserver/btcpayserver-translator/blob/098e3541ba5a1b8a688e1ef41d4538580fd5d564/manifest.json
        migrationBuilder.Sql("""
            UPDATE lang_dictionaries AS dictionary
            SET metadata = COALESCE(dictionary.metadata, '{}'::jsonb) || jsonb_build_object('code', pack.code)
            FROM (VALUES
                ('Amharic', 'am-ET'),
                ('Arabic', 'ar'),
                ('Armenian', 'hy'),
                ('Azerbaijani', 'az'),
                ('Bosnian', 'bs-BA'),
                ('Bulgarian', 'bg-BG'),
                ('Catalan', 'ca-ES'),
                ('Chinese (Simplified)', 'zh-CN'),
                ('Chinese (Traditional)', 'zh-TW'),
                ('Croatian', 'hr-HR'),
                ('Czech', 'cs-CZ'),
                ('Danish', 'da-DK'),
                ('Dutch', 'nl-NL'),
                ('Finnish', 'fi-FI'),
                ('French', 'fr-FR'),
                ('Georgian', 'ka'),
                ('German', 'de-DE'),
                ('Greek', 'el-GR'),
                ('Hebrew', 'he'),
                ('Hindi', 'hi'),
                ('Hungarian', 'hu-HU'),
                ('Icelandic', 'is-IS'),
                ('Indonesian', 'id'),
                ('Italian', 'it-IT'),
                ('Japanese', 'ja-JP'),
                ('Kazakh', 'kk-KZ'),
                ('Korean', 'ko'),
                ('Latvian', 'lv'),
                ('Nepali', 'ne-NP'),
                ('Norwegian', 'no'),
                ('Persian', 'fa'),
                ('Polish', 'pl'),
                ('Portuguese (Brazil)', 'pt-BR'),
                ('Portuguese (Portugal)', 'pt-PT'),
                ('Romanian', 'ro'),
                ('Russian', 'ru-RU'),
                ('Serbian', 'sr'),
                ('Slovak', 'sk-SK'),
                ('Slovenian', 'sl-SI'),
                ('Spanish', 'es-ES'),
                ('Swahili', 'sw'),
                ('Swedish', 'sv'),
                ('Thai', 'th-TH'),
                ('Turkish', 'tr'),
                ('Ukrainian', 'uk-UA'),
                ('Vietnamese', 'vi-VN')
            ) AS pack(name, code)
            WHERE lower(dictionary.dict_id) = lower(pack.name)
              AND dictionary.source = 'LanguagePack'
              AND NULLIF(btrim(dictionary.metadata->>'code'), '') IS NULL;
            """);

        // Map the former bundled checkout locales to dictionary names, even when
        // the corresponding language pack has not been installed yet.
        migrationBuilder.Sql("""
            UPDATE "Stores" AS store
            SET "StoreBlob" = jsonb_set(store."StoreBlob", '{storefrontLanguage}', to_jsonb(pack.name))
            FROM (VALUES
                ('am-ET', 'Amharic'),
                ('ar', 'Arabic'),
                ('az', 'Azerbaijani'),
                ('bg-BG', 'Bulgarian'),
                ('bs-BA', 'Bosnian'),
                ('ca-ES', 'Catalan'),
                ('cs-CZ', 'Czech'),
                ('da-DK', 'Danish'),
                ('de-DE', 'German'),
                ('el-GR', 'Greek'),
                ('en', 'English'),
                ('es-ES', 'Spanish'),
                ('fa', 'Persian'),
                ('fi-FI', 'Finnish'),
                ('fr-FR', 'French'),
                ('he', 'Hebrew'),
                ('hi', 'Hindi'),
                ('hr-HR', 'Croatian'),
                ('hu-HU', 'Hungarian'),
                ('hy', 'Armenian'),
                ('id', 'Indonesian'),
                ('is-IS', 'Icelandic'),
                ('it-IT', 'Italian'),
                ('ja-JP', 'Japanese'),
                ('ka', 'Georgian'),
                ('kk-KZ', 'Kazakh'),
                ('ko', 'Korean'),
                ('lv', 'Latvian'),
                ('nl-NL', 'Dutch'),
                ('no', 'Norwegian'),
                ('np-NP', 'Nepali'),
                ('pl', 'Polish'),
                ('pt-BR', 'Portuguese (Brazil)'),
                ('pt-PT', 'Portuguese (Portugal)'),
                ('ro', 'Romanian'),
                ('ru-RU', 'Russian'),
                ('sk-SK', 'Slovak'),
                ('sl-SI', 'Slovenian'),
                ('sr', 'Serbian'),
                ('sv', 'Swedish'),
                ('th-TH', 'Thai'),
                ('tr', 'Turkish'),
                ('uk-UA', 'Ukrainian'),
                ('vi-VN', 'Vietnamese'),
                ('zh-SG', 'Chinese (Simplified)'),
                ('zh-SP', 'Chinese (Simplified)'),
                ('zh-TW', 'Chinese (Traditional)'),
                ('zu', 'Zulu')
            ) AS pack(code, name)
            WHERE lower(store."StoreBlob"->>'defaultLang') = lower(pack.code)
              AND NULLIF(store."StoreBlob"->>'storefrontLanguage', '') IS NULL;
            """);
    }
}
