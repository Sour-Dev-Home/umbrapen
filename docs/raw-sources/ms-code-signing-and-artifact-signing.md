- URL: https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options ; https://learn.microsoft.com/en-us/windows/apps/publish/faq/get-started-with-the-microsoft-store (FAQ Q11, text also in /publish/get-started) ; https://learn.microsoft.com/en-us/azure/artifact-signing/quickstart ; https://learn.microsoft.com/en-us/azure/artifact-signing/faq ; https://azure.microsoft.com/en-us/pricing/details/artifact-signing/
- Read: 2026-12-21
- Licence: quoted for review
- Commit: n/a

> "the Microsoft Store automatically re-signs your package with a Microsoft certificate during the publishing process, replacing any existing signature." (MSIX/AppX only)
> "The Store does **not** re-sign MSI or EXE installers. ... you must Authenticode-sign it yourself"
code-signing-options table: "Azure Artifact Signing (formerly Trusted Signing) | ~$9.99/month | Organizations: USA, Canada, EU, UK. Individuals: USA and Canada only | reputation builds over time; initial warnings expected | Store eligible: No"
Quickstart: "Public Trust certificates are available to organizations in the United States, Canada, the European Union, the United Kingdom, Australia, New Zealand, Japan, South Korea, Singapore, Switzerland, Norway, and Israel. Individual developers must be located in the United States or Canada."
Quickstart: individual validation needs a billing account "with an Account Type of Individual", legal name matching government ID.
FAQ: "Artifact Signing doesn't support free, trial, or sponsored Azure subscriptions ... you must have a paid Azure subscription."
FAQ: "Artifact Signing doesn't issue Extended Validation (EV) certificates."
Azure pricing page: Basic 5,000 signatures/month, Premium 100,000; the price cells render as "$-" (no amount shown). The ~$9.99 figure comes only from the Learn comparison table.
