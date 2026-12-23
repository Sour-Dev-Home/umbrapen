- URL: https://developer.apple.com/documentation/xcode/configuring-your-first-xcode-cloud-workflow ;
  https://developer.apple.com/documentation/xcode/xcode-cloud-workflow-reference ;
  https://developer.apple.com/documentation/xcode/getting-started-with-xcode-cloud ;
  https://developer.apple.com/documentation/xcode/setting-up-your-project-to-use-xcode-cloud ;
  https://developer.apple.com/documentation/xcode/connecting-xcode-cloud-to-github ;
  https://developer.apple.com/documentation/xcode/configuring-start-conditions ;
  https://developer.apple.com/documentation/xcode/creating-a-workflow-that-builds-your-app-for-distribution ;
  https://developer.apple.com/documentation/xcode/making-dependencies-available-to-xcode-cloud ;
  https://developer.apple.com/documentation/xcode/writing-custom-build-scripts ;
  https://developer.apple.com/documentation/appstoreconnectapi/products ;
  https://developer.apple.com/documentation/appstoreconnectapi/workflows ;
  https://developer.apple.com/documentation/appstoreconnectapi/cibuildruncreaterequest ;
  https://developer.apple.com/xcode-cloud/get-started/ ;
  https://developer.apple.com/help/account/certificates/cloud-managed-certificates/ ;
  https://developer.apple.com/help/app-store-connect/test-a-beta-version/add-internal-testers/ ;
  https://developer.apple.com/videos/play/wwdc2021/10204/ ; https://developer.apple.com/videos/play/wwdc2021/10268/ ;
  https://github.com/apps/xcode-cloud
- Read: 2026-12-23 (documentation pages through their JSON form under `developer.apple.com/tutorials/data/`)
- Licence: quoted for review (Apple Inc.)
- Commit: n/a

## Is a Mac needed? Yes, for the first workflow (verbatim)

First workflow:
> You need to configure your first Xcode Cloud workflow in Xcode.

> Use Xcode to initially configure your project or workspace to use Xcode Cloud. After you complete your first build, use
> either Xcode or App Store Connect to configure additional workflows, access build information, and more.

Workflow reference:
> You need to use Xcode to initially configure your project or workspace to use Xcode Cloud. However, after you’ve started
> your first build, you can edit and create workflows in either Xcode or App Store Connect.

Requirements: "Be enrolled in the Apple Developer Program. Use Xcode 15 or later. Add your Apple Account under Accounts in
Xcode Settings."

The App Store Connect API doesn't get around it. Its page for Xcode Cloud products lists only `GET` and `DELETE` calls.
Control: the page for workflows, read the same way, lists `POST-v1-ciWorkflows`, and that call is "for an Xcode Cloud
product", so the product must exist first.

## Who holds the keys

"Distribute apps in Xcode with cloud signing" (2021):
> with cloud signing, certificates and private keys will be stored in the cloud, meaning you will no longer need to manually
> set them up locally when using automatic signing.

> A copy of those hashes are then sent to our servers, who, using a private key and certificate, signs your app in the cloud.

"Explore Xcode Cloud workflows" (2021):
> notice that I didn't have to manage provisioning profiles or code-signing identities. Xcode Cloud handles this
> automatically for you.

Cloud-managed certificates (help page):
> Cloud-managed certificates are associated with your Apple Developer Program membership and managed remotely.

> A new cloud-managed certificate is automatically created 90 days before expiration when new signing requests are received.

The first session also says that a Developer can be given "Access to Cloud Managed Distribution Certificate".

## Access to the repository

> If you host your code as part of a GitHub organization, the person who first configures a project to use Xcode Cloud must
> be an organization owner.

> Review the GitHub app that Apple provides on the GitHub website and choose to only install it for your project’s
> repository. Don’t install it for every repository.

> Xcode Cloud only fetches your code when it starts builds on ephemeral virtual machines. After the builds complete, Xcode
> Cloud deletes your files and never stores your code.

## The project

> Use shared schemes.

> Allow Xcode to manage signing for you.

> Xcode Cloud requires a consistent Xcode project or workspace that’s continuously present. If you use a third-party tool
> that dynamically generates or edits your project or workspace, the initial configuration of Xcode Cloud and subsequent
> builds may fail.

Xcode adds `xcshareddata/xcodecloud/manifest.json` to the project.

Packages: "Xcode Cloud doesn’t use automatic package resolution and instead relies on the Package.resolved file". Public
packages need no setup. "If you use private dependencies, Xcode Cloud helps you access them."

Scripts of the repository run during a build (`ci_scripts`, the page about custom build scripts).

## Starting a build

> To support starting a build manually without tying it to a Git event or a schedule, add a Manual Start condition and
> configure the specific branches, tags, and pull requests to which it applies.

The API's request to start a build names a workflow and `sourceBranchOrTag`, `pullRequest` or an earlier `buildRun`. **It has no
field for a commit.** The email about a build and the API's answer name "the commit it used for the build".

The suggested first workflow "Starts a build for each change to your Git repository’s default branch".

For distribution: "Restrict editing in the General settings of the workflow", and "select Clean to configure the workflow so
it starts builds without cached data".

## Delivery, logs and price

Add internal testers:
> You must always manually add builds created by Xcode Cloud to groups in App Store Connect.

The page about distribution workflows says something else: a post-action adds testers, who then "receive the update".

> You can access build information and artifacts for 30 days from the moment Xcode Cloud completes a build.

Logs are in Xcode and in App Store Connect, under the build's action.

> You’ll get 25 compute hours per month for free.

## Not found on these pages
- Which permissions Apple's GitHub app asks for. GitHub shows them only when it is installed.
- A plain statement that a script running in an Xcode Cloud build can't use the signing service itself.
- Whether a later change of repository or bundle ID needs Xcode again.
