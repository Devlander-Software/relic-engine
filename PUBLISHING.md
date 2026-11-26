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
      hostnames (none found on 2026-11-25), and for game-specific names: `DamageKind` still names one game's tools, and a
      test comment and some changelog entries mention Relic Hollow.
- [x] **Documentation accurate.** README examples compile against the released API; troubleshooting reflects real errors.
      `ReadmeQuickStartTests` runs the quick start and fails if a public type is missing from the API reference.
- [ ] **Version and changelog finalized.** Set the release version in `package.json`, move the changelog entry out of
      "Unreleased" with a date, tag the release.
- [ ] **Tests green.** EditMode tests pass on the supported Unity versions.
- [ ] **Flip the switch.** Only then remove `"private": true` from `package.json` (this is the only metadata change needed).

## Documentation while private

Until the package is public, its documentation is `README.md`, `CHANGELOG.md` and the Minimal Adventure sample's own
README. There is no documentation website, wiki or generated API site. Keep the README's examples and use cases matching
the code, and point use cases at the sample file that shows them. Decide on a separate docs site only after the package
goes public, and only if the README has outgrown a single page.
