using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BTCPayServer.Data.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261129120000_TranslationOverrides")]
public class TranslationOverrides : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE lang_translation_overrides (
                dict_id text NOT NULL REFERENCES lang_dictionaries(dict_id) ON UPDATE CASCADE ON DELETE CASCADE,
                sentence text NOT NULL,
                translation text NOT NULL,
                PRIMARY KEY (dict_id, sentence)
            );

            -- Snapshot stored inheritance, not built-in defaults. A visited path also
            -- makes malformed cyclic fallback chains safe to upgrade.
            CREATE TEMP TABLE translation_chains ON COMMIT DROP AS
            WITH RECURSIVE chain AS (
                SELECT dict_id AS root, dict_id, fallback, 0 AS depth, ARRAY[dict_id] AS path
                FROM lang_dictionaries
                UNION ALL
                SELECT c.root, d.dict_id, d.fallback, c.depth + 1, c.path || d.dict_id
                FROM chain c JOIN lang_dictionaries d ON d.dict_id=c.fallback
                WHERE NOT d.dict_id=ANY(c.path)
            )
            SELECT * FROM chain;

            CREATE TEMP TABLE translation_snapshots ON COMMIT DROP AS
            SELECT DISTINCT ON (c.root, btrim(t.sentence))
                c.root AS dict_id, btrim(t.sentence) AS sentence, btrim(t.translation) AS translation
            FROM translation_chains c JOIN lang_translations t ON t.dict_id=c.dict_id
            WHERE NULLIF(btrim(t.translation), '') IS NOT NULL
            ORDER BY c.root, btrim(t.sentence), c.depth;

            UPDATE lang_dictionaries d
            SET metadata = COALESCE(d.metadata, '{}'::jsonb) || jsonb_build_object(
                'code', COALESCE((
                    SELECT NULLIF(btrim(p.metadata->>'code'), '')
                    FROM translation_chains c JOIN lang_dictionaries p ON p.dict_id=c.dict_id
                    WHERE c.root=d.dict_id AND NULLIF(btrim(p.metadata->>'code'), '') IS NOT NULL
                    ORDER BY c.depth LIMIT 1
                ), 'en'),
                'rtl', COALESCE((
                    SELECT (p.metadata->>'rtl')::boolean
                    FROM translation_chains c JOIN lang_dictionaries p ON p.dict_id=c.dict_id
                    WHERE c.root=d.dict_id AND p.metadata->>'rtl' IS NOT NULL
                    ORDER BY c.depth LIMIT 1
                ), false)
            );

            DELETE FROM lang_translations;
            INSERT INTO lang_translations (dict_id, sentence, translation)
            SELECT dict_id, sentence, translation FROM translation_snapshots WHERE dict_id<>'English';
            INSERT INTO lang_translation_overrides (dict_id, sentence, translation)
            SELECT dict_id, sentence, translation FROM translation_snapshots WHERE dict_id='English';

            DROP VIEW translations;
            ALTER TABLE lang_dictionaries DROP COLUMN fallback;
            """);
    }
}
