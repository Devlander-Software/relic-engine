# Publishing checklist

The package is private (`"private": true` in `package.json`). Do not publish it or make the repository public until every
item below is done.

- [x] **License chosen.** MIT (2026-11-26): `LICENSE` holds the MIT text, `package.json` has `"license": "MIT"`, and
      `licensesUrl` points at the LICENSE file.
- [ ] **Third-party assets and code checked.** Confirm every file in the package is original or under a compatible license.
      The package currently has no third-party code and no art or audio.
- [x] **Real URLs.** `package.json` (`documentationUrl`, `changelogUrl`, `licensesUrl`, `repository.url`) and the README
      point at `github.com/Devlander-Software/relic-engine`; no `example.invalid` placeholders are left.
- [ ] **No private data or game-specific names.** Search the package for machine paths, usernames, tokens and internal
      hostnames (none found on 2026-11-25), and for game-specific names: `DamageKind` no longer names one game's tools
      (L4), but a test comment and some changelog entries mention Relic Hollow.
- [x] **Documentation accurate.** README examples compile against the released API; troubleshooting reflects real errors.
      `ReadmeQuickStartTests` runs the quick start and fails if a public type is missing from the API reference.
- [x] **Version and changelog finalized.** Set the release version in `package.json`, move the changelog entry out of
      "Unreleased" with a date, tag the release. Done for 0.2.0 (2026-11-26) and 0.3.0 (2026-12-02): annotated tags
      `v0.2.0` and `v0.3.0` and their GitHub releases. Repeat for the version that goes public.
- [x] **Tests green.** EditMode tests pass on the supported Unity versions. 2026-12-02 (0.3.0) on Unity 6000.5.4f1
      (`package.json` supports 6000.5 only), run locally: EditMode 184 passed, PlayMode 20 passed. CI hasn't run yet;
      check that it is green before publishing.
- [ ] **Flip the switch.** Only then remove `"private": true` from `package.json` (this is the only metadata change needed).

## Documentation while private

Until the package is public, its documentation is `README.md`, `CHANGELOG.md` and the Minimal Adventure sample's own
README. There is no documentation website, wiki or generated API site. Keep the README's examples and use cases matching
the code, and point use cases at the sample file that shows them. Decide on a separate docs site only after the package
goes public, and only if the README has outgrown a single page.
