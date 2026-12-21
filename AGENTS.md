## Artifacts
- Store all AI model artifacts (design specs, implementation plans, architecture notes, research summaries, and scratch documentation) in the `.artifacts/` folder at the repository root.
- `.artifacts/` is gitignored and must not be committed to version control.

## Git Commits
- Before finishing any task that modifies repository files, stage the files you changed and commit them (unless the user explicitly asks not to commit).
- Follow the `git-commit` skill (`.agents/skills/git-commit/SKILL.md`) to review the staged diff, keep commits atomic, match the repository's commit message style, and verify the resulting commit.
- Never stage unrelated user modifications, secrets, or files in `.artifacts/`.