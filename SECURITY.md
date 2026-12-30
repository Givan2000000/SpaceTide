# Reporting a security or privacy issue

[Report a vulnerability privately on GitHub](https://github.com/zitahdev/SpaceTide/security/advisories/new)
or email **support@spacetide.app**. Use either channel for problems that could expose private files, allow
unintended changes or affect a download. Include the SpaceTide version, the Windows version and steps to
reproduce the issue with example files.

Scan reports, screenshots and crash logs can contain account names and file paths. Remove personal details before sharing them. Keep purchase links, credentials and signing material out of reports.

For ordinary bugs and feature requests, use [GitHub Issues](https://github.com/zitahdev/SpaceTide/issues).

## Independent review

Independent reviews are welcome. Start with a [released version](https://github.com/zitahdev/SpaceTide/releases),
[build it locally](README.md#build) and [run the tests](CONTRIBUTING.md#testing-a-change) with disposable files.
Three questions are especially important for a file manager.

- Does a failed [move between drives](src/Spacetide/Cli/Tests/CopyFixtures.cs) leave the original intact?
- Does a [Recycle Bin request](src/Spacetide/Cli/Tests/DataSafetyFixtures.cs) leave a file in place if Windows cannot recycle it?
- Does the [updater](src/Spacetide/Cli/Tests/UpdateDownloadFixtures.cs) reject an installer with an unexpected signature?

For a review report, identify the source revision, the parts reviewed, any checks you could not run and the
results of retesting fixes. Please use the private channels above for findings that could put users at risk.
