# Agent Instructions

Read the human-facing [maintainer handbook](docs/maintainers/README.md) before changing repository behavior or process. `SECURITY.md` remains the canonical security policy.

Report vulnerabilities privately as described in [SECURITY.md](SECURITY.md). For fixes to already reported vulnerabilities, open pull requests in `btcpayserver/btcpayserver` by default unless a maintainer requests private review. Keep private advisory discussions out of public pull requests.

Read [GLOSSARY.md](GLOSSARY.md) for domain terminology. Use its canonical terms when discussing or changing domain behavior.

When running tests, always set `PLAYWRIGHT_HEADLESS=true` so Playwright cannot open browser windows.

Agent workflow overlays live in project skills:

- `.agents/skills/bem-conventions/SKILL.md`
- `.agents/skills/btcpayserver-migrations/SKILL.md`
- `.agents/skills/btcpayserver-changelog/SKILL.md`
- `.agents/skills/btcpayserver-pr-descriptions/SKILL.md`
- `.agents/skills/btcpayserver-configuration/SKILL.md`
- `.agents/skills/playwright-test-patterns/SKILL.md`
- `.agents/skills/razor-localization/SKILL.md`

Load the relevant skill for its advertised task. Skills add agent execution and verification details; project conventions belong in the maintainer handbook.
