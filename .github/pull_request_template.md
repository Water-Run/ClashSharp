## What and why

<!-- What does this change, and why is it needed? Link the issue it addresses. -->

## Verification

<!-- The commands you ran and their results. For interface changes, add screenshots in a light and a dark theme. -->

- [ ] `dotnet build ClashSharp/ClashSharp.slnx -c Release -p:Platform=x64` has no warnings
- [ ] The affected test projects pass, and a fixed bug has a regression test
- [ ] `dotnet format ClashSharp/ClashSharp.slnx --verify-no-changes` reports no changes
- [ ] Interface text is added to all eight localization catalogs
- [ ] User-visible changes are listed in `CHANGELOG.md`
- [ ] No secrets, signing material, subscription URLs or personal data are included
