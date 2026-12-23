---
name: dynamo-public-disclosure
description: Keep sensitive detail out of public text in Dynamo repos. Use before writing or reviewing any PR title or description, commit message, branch name, code comment, review comment, or issue comment for a change that fixes a vulnerability, adds a protection against attack or abuse, handles secrets, or follows an incident. Also use when a code review of any change turns up an unfixed security weakness.
---

# Dynamo public disclosure

## When to use

- Writing or reviewing public text for a change that fixes a vulnerability, adds a protection against attack or abuse, handles secrets, or follows an incident.
- Reviewing a PR whose text explains why a protection was added.
- A review turns up a weakness that isn't fixed yet, whatever the PR is about.

## When not to use

- Ordinary features and bug fixes with no security relevance. Use dynamo-pr-description. Touching files, permissions, or limits doesn't by itself make a change security-related, but hardening them against misuse does.
- Unsure whether a change protects against misuse? Ask the author before writing public text.

## Inputs expected

The diff, and the draft text to be published.

## Output format

Public text that describes what the change does, plus a list of anything removed so the author can record it privately.

---

## Why this matters

These repos are public. PR descriptions, commits, code comments, and review comments can be read by anyone. Notification emails can't be recalled, and edited text stays in the edit history until that revision is deleted.

## Workflow

1. Write what the change does, in neutral terms.
2. Remove everything in the "Keep private" list.
3. Check every public surface: title, description, branch name, commit messages, code comments, file names, test names, review replies, release notes, and issue titles.
4. Tell the author to record the removed detail in Jira or Confluence, with restricted access. Public text references only the ticket number.
5. Show the draft to a human before publishing. Don't publish it yourself.

## Keep private

- What happened: events, timelines, how an attack or misuse worked.
- Who was affected, including anything that lets a reader find them, such as a link to the related issue.
- Current weaknesses: gaps a change doesn't cover, protective settings that aren't visible in the public code, and unfixed problems found along the way.
- Indicators: scripts, commands, addresses, file names, or account names used in an attack or misuse.

## Keep public

- The DYN ticket number. It satisfies the template's link requirement. Don't link a GitHub issue that would lead readers to affected people or incident detail.
- Published CVE or advisory IDs.
- Regression tests. Name them for the expected behavior and use neutral inputs.

## Unfixed weaknesses

A weakness is something that could let someone get past a protection, reach data, or run something they shouldn't. Comment on ordinary bugs as usual.

Report weaknesses to the maintainers directly. Never post or hint at them in a PR, issue, or review comment. "I have a concern I can't discuss here" still tells readers where to look.

When a review finds one:

1. Write a private note for the person to send to the author or a maintainer. Don't post it on GitHub.
2. If it is in the change under review, tell the person to hold approval until it is resolved.
3. If it is in the change under review and someone else might merge first, suggest only a neutral public comment, such as "Let's sync before merging."

## Examples

| Surface | Avoid | Use |
|---|---|---|
| Purpose | "Passwords were showing up in logs after \<event\>." | "Removes credentials from log output." |
| Code comment | "Stops the crash someone triggered with \<input\>." | "Validate the length before parsing." |
| Commit message | "Fix sign-in bypass through \<method\>." | "Require a valid session for this request." |
| Review comment | "This still lets \<bypass\> through." | No public comment. Send the author a private note. |
| AI disclosure scenario | "A user got in by \<method\>." | "Tracked in DYN-1234." |

## Boundaries

- ✅ Always: describe behavior, and flag sensitive detail to the author.
- ⚠️ Ask first: editing text that is already public, including old revisions.
- 🚫 Never: paste incident detail into public text, even to justify a change to a reviewer.
