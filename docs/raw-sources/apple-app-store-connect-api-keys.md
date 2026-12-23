- URL: https://developer.apple.com/tutorials/data/documentation/appstoreconnectapi/creating-api-keys-for-app-store-connect-api.json ;
  https://developer.apple.com/tutorials/data/documentation/appstoreconnectapi/revoking-api-keys.json ;
  https://developer.apple.com/help/app-store-connect/get-started/app-store-connect-api/ ;
  https://developer.apple.com/help/app-store-connect/reference/account-management/role-permissions/
- Read: 2026-12-23
- Licence: quoted for review (Apple Inc.)
- Commit: n/a

## Excerpts (verbatim)

Creating API keys:
> -Team: Access to all apps, with varying levels of access based on selected roles. -Individual: Access and roles of the
> associated user. Individual keys aren’t able to use Provisioning endpoints, access <sales-and-finance>, or notaryTool.

> keys with the Admin role have broad permissions and can do things like create new users and delete users. Team API keys
> can access all apps, regardless of their role. The roles that apply to keys are the same roles that apply to users on
> your team

> The private key is available for download a single time

> Don’t share your keys, store keys in a code repository, or include keys in client-side code. If the key becomes lost or
> compromised, remember to revoke it immediately.

Revoking API keys:
> A revoked API key denies access to the App Store Connect API on your organization’s behalf. Once you revoke an API key,
> you can’t reinstate it.

App Store Connect API (help page):
> To get started, the Account Holder must request access to the API in App Store Connect.

> Once submitted, your request is reviewed and approved on a case-by-case basis.

> Once you generate an API key, you can’t edit its name or access level.

Role descriptions: Admins have "many of the same responsibilities as the Account Holder". App Manager: "Manages all
aspects of an app, such as pricing, App Store information, and app development and delivery." Developer: "Manages
development and delivery of an app."

Which roles may upload a build is in `apple-testflight.md`: Developer is the least of them.
