## What does this PR do?
<!-- Briefly describe your change, bug fix, or new tool. -->

## Related Issue
<!-- Closes #... (if applicable) -->

## Checklist
- [ ] `dotnet build Totool.sln -c Release -p:Platform=x64` succeeds with `0` warnings and `0` errors
- [ ] `dotnet test Totool.Tests\Totool.Tests.csproj -c Release -p:Platform=x64` passes
- [ ] Tested locally in Windows File Explorer (if UI or shell extension changed)
- [ ] Updated `README.md` (if adding a new user-facing tool or file format)
