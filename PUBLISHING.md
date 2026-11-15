# Publishing checklist

The package is private (`"private": true` in `package.json`). Do not publish, make the repository public, or add a public
license until every item below is done.

- [ ] **License chosen.** Replace the placeholder in `LICENSE` ("TBD") with the chosen license text, and set `licensesUrl` and
      (if used) `license` metadata in `package.json`.
- [ ] **Third-party assets and code checked.** Confirm every file in the package is original or under a compatible license.
      The package currently has no third-party code and no art or audio.
- [ ] **No private URLs or data left in the package.** Replace the `example.invalid` placeholders in `package.json`
      (`documentationUrl`, `changelogUrl`, `licensesUrl`, `repository.url`) and README with real ones. Search the package for
      machine paths, usernames, tokens, internal hostnames and game-specific names.
- [ ] **Documentation accurate.** README examples compile against the released API; troubleshooting reflects real errors.
- [ ] **Version and changelog finalized.** Set the release version in `package.json`, move the changelog entry out of
      "Unreleased" with a date, tag the release.
- [ ] **Tests green.** EditMode tests pass on the supported Unity versions.
- [ ] **Flip the switch.** Only then remove `"private": true` from `package.json` (this is the only metadata change needed).
