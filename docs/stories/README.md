# Stories

Stories live as issues in Forgejo: <https://repos.server.rsp/georgian/fluxor-viewer/issues>. The issue title starts with the story ID, whose prefix names the epic (e.g. `MW-2: …`). Vocabulary follows [GLOSSARY.md](../../GLOSSARY.md); design in [architecture.md](../architecture.md).

- **Epics** are the ID prefixes: PK (packaging), MW (middleware), IN (ingest), UI (viewer UI).
- **Acceptance criteria** are the checklist in each issue. Close the issue when it's done, with a comment naming the commit.

Stories up to UI-13 were tracked in a Gitea instance that no longer exists; git history still names them.

```sh
fj -H repos.server.rsp issue search -r georgian/fluxor-viewer                  # open stories
fj -H repos.server.rsp issue search -r georgian/fluxor-viewer --state closed   # done
fj -H repos.server.rsp issue view 1                                            # one story, by issue number
```
