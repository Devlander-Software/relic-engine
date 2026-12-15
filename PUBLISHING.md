# Publishing checklist

The package is private (`"private": true` in `package.json`). Do not publish it or make the repository public until every
item below is done.

- [x] **License chosen.** MIT (2026-11-26): `LICENSE` holds the MIT text, `package.json` has `"license": "MIT"`, and
      `licensesUrl` points at the LICENSE file.
- [x] **Third-party assets and code checked.** Every file in the package is original. Checked 2026-12-03 (`relic-engine#33`,
      P1): the tracked files are C# sources, assembly definitions, Markdown, the CI workflow, `package.json`, `.gitignore`
      and `LICENSE`, with Unity `.meta` files; there is no art, audio, binary or vendored code, no copyright or licence
      header besides `LICENSE`, no "adapted from" or "based on" credits, and no URLs except Devlander-Software's own
      repository and standard references (Keep a Changelog, Semantic Versioning, GameCI). Check again before publishing
      if anything is added.
- [x] **Real URLs.** `package.json` (`documentationUrl`, `changelogUrl`, `licensesUrl`, `repository.url`) and the README
      point at `github.com/Devlander-Software/relic-engine`; no `example.invalid` placeholders are left.
- [x] **No private data or game-specific names.** Searched 2026-12-03 (`relic-engine#33`, P1) for machine paths
      (`/Users/`, `/Volumes/`, drive letters), usernames, email addresses, tokens and keys (`ghp_`, `github_pat`, `sk-`,
      `AKIA`, private key headers), internal hostnames and private IP ranges, and the names of Devlander's games: none in
      the code, tests, samples or README. The one test comment that named a game (`Tests/Runtime/RuntimeTestSupport.cs`)
      now says "the host game". `DamageKind` no longer names one game's tools (L4). `CHANGELOG.md` keeps game names on
      purpose: it is the history of where features came from.
- [x] **Documentation accurate.** README examples compile against the released API; troubleshooting reflects real errors.
      `ReadmeQuickStartTests` runs the quick start and fails if a public type is missing from the API reference.
- [x] **Version and changelog finalized.** Set the release version in `package.json`, move the changelog entry out of
      "Unreleased" with a date, tag the release. Done for 0.2.0 (2026-11-26), 0.3.0 (2026-12-02) and 0.4.0
      (2026-12-15): annotated tags `v0.2.0`, `v0.3.0` and `v0.4.0` and their GitHub releases. Repeat for the version that goes public.
- [x] **Tests green.** EditMode tests pass on the supported Unity versions. 2026-12-15 (0.4.0) on Unity 6000.5.4f1
      (`package.json` supports 6000.5 only), run locally: EditMode TODO passed, PlayMode TODO passed. CI hasn't run yet;
      check that it is green before publishing.
- [ ] **Flip the switch.** Only then remove `"private": true` from `package.json` (this is the only metadata change needed).

## Documentation while private

Until the package is public, its documentation is `README.md`, `CHANGELOG.md` and the Minimal Adventure sample's own
README. There is no documentation website, wiki or generated API site. Keep the README's examples and use cases matching
the code, and point use cases at the sample file that shows them. Decide on a separate docs site only after the package
goes public, and only if the README has outgrown a single page.
