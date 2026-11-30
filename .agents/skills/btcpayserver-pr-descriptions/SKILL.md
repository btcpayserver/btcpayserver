---
name: btcpayserver-pr-descriptions
description: Use when writing, reviewing, or improving pull request descriptions for BTCPayServer. Focuses on non-technical, user-centered descriptions and useful visual evidence.
---

# BTCPayServer Pull Request Descriptions

## Required context

Before writing, reviewing, or modifying a pull request description:

1. Read `docs/maintainers/coding-conventions.md`.
2. Inspect the actual diff and relevant repository context. Do not infer product impact from the PR title alone.
3. If the change affects the Greenfield API contract, also read `docs/maintainers/greenfield-api.md` before continuing.

Do not draft or modify the pull request description until the required files above have been read.

A change affects the Greenfield API contract when it changes or adds API routes, status codes, controller behavior, public request or response models, permissions, serialization, `BTCPayServerClient`, webhooks, OpenAPI definitions, or other externally observable API behavior.

## PR description requirements

Follow the [Pull Requests conventions](../../../docs/maintainers/coding-conventions.md#pull-requests). The maintainer handbook is the source of truth for description content and style.

## GitHub CLI formatting

When creating or editing PR descriptions with `gh pr create` or `gh pr edit`:

- Pass real multiline Markdown so GitHub renders paragraphs, lists, and code blocks correctly.
- Do not pass literal `\n` sequences in quoted strings.
- Use a heredoc, a temporary body file, or Bash ANSI-C quoting (`$'...'`) when invoking `gh` from the shell.
