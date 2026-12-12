# Builds and releases through GitHub Actions

Every push to `main` runs the release automation tests. Once both desktop ZIPs are ready, the **Release** job publishes them on GitHub. When a push changes the runnable game, CI also uploads one signed build for iPhone and iPad and one native Apple silicon Mac build. Internal testers receive each build after processing. External testers use the same builds through the public invitation once Apple approves them. [CI runs](https://github.com/MikeMcQuaid/Infinigame/actions/workflows/ci.yml) · [Join the beta](https://testflight.apple.com/join/1GUH8Zjn)

## Unity setup

The GitHub-hosted runners activate Unity Personal online with the pinned GameCI CLI. The two Unity credentials are already configured under **Settings > Secrets and variables > Actions**. [Repository secrets](https://github.com/MikeMcQuaid/Infinigame/settings/secrets/actions) · [Pinned GameCI activation logic](https://github.com/game-ci/cli/blob/v0.1.76/dist/platforms/mac/steps/licensing_method.sh)

| Secret | Value |
|---|---|
| `UNITY_EMAIL` | The email address you use to sign in to the Unity ID that holds your Personal licence. |
| `UNITY_PASSWORD` | The ordinary password for that Unity ID, entered on its own. |

**Two-factor authentication.** GameCI accepts the password and has no input for an authenticator code, recovery code or interactive device verification. If activation reports a challenge, changing the password secret will not resolve it. To use the same account and turn off its authenticator, open **Unity Dashboard > profile > Account > Security > Account security**, click the trash icon beside the authenticator and confirm **Remove**. This removes the second factor for the entire Unity account. Unity may still ask you by email to verify an unfamiliar runner. Check that email and retry the job. [Unity account security](https://docs.unity.com/en-us/cloud/accounts/manage-account-security) · [GameCI’s headless sign-in diagnostics](https://github.com/game-ci/cli/blob/v0.1.76/dist/platforms/mac/steps/licensing_method.sh#L190-L203)

**Local licence files.** Hosted builds need neither a `.ulf` file nor a `UNITY_LICENSE` secret. On macOS, Unity lists `$HOME/Library/Unity/licenses/UnityEntitlementLicense.xml` for named-user licences and `/Library/Application Support/Unity/Unity_lic.ulf` for serial-based licences. To check for the former without displaying its contents, run `ls -l "$HOME/Library/Unity/licenses/UnityEntitlementLicense.xml"`. A quoted leading `~` is literal in zsh. [Unity licence file locations](https://docs.unity3d.com/Manual/ActivationFAQ.html)

### Set up Infinigame in App Store Connect

1. Open **App Store Connect > Apps**. If Infinigame already appears, open it. Otherwise choose **+ > New App**, select **iOS** for both iPhone and iPad, enter `Infinigame` as the name if available and choose your primary language. Select your registered bundle ID `com.mikemcquaid.Infinigame`, enter a unique private SKU such as `INFINIGAME-IOS`, choose user access and click **Create**. [Open Apps](https://appstoreconnect.apple.com/apps) · [Apple’s app record guide](https://developer.apple.com/help/app-store-connect/create-an-app-record/add-a-new-app/)
2. Open **Infinigame > TestFlight**. Click **+** beside **Internal Testing**, name the group (for example, `Playtesting`), enable **automatic distribution** to receive future uploads and click **Create**. Select **Invite Testers**, tick your own App Store Connect account and click **Add**. Other internal testers need an eligible App Store Connect account with access to Infinigame. [Apple’s internal testing guide](https://developer.apple.com/help/app-store-connect/test-a-beta-version/add-internal-testers/)

### Enable shared iCloud saves

Use the existing App ID `com.mikemcquaid.Infinigame` for iPhone, iPad, Mac TestFlight and the direct Mac download. It identifies the installed game. The separate **iCloud container** `iCloud.com.mikemcquaid.Infinigame` holds each player's three private expedition slots. Sanductor uses the same naming convention with its own container. The game checks for save changes while running, so enabling push notifications or obtaining an APNs key is unnecessary.

#### 1. Enable CloudKit on the existing App ID

1. Sign in to Apple Developer as the Account Holder or an Admin. Select the team that distributes Infinigame if you belong to more than one. Open **Certificates, Identifiers & Profiles → Identifiers**, select **App IDs** in the filter and open the row whose **Bundle ID** is exactly `com.mikemcquaid.Infinigame`. [Open Identifiers](https://developer.apple.com/account/resources/identifiers/list)
2. Under **Capabilities**, tick **iCloud**. Under **Compatibility**, choose **Include CloudKit support**, then **Edit** next to iCloud. [Apple’s capability instructions](https://developer.apple.com/help/account/identifiers/enable-app-capabilities/)
3. If `iCloud.com.mikemcquaid.Infinigame` already appears, select it. Otherwise open **Identifiers → + → iCloud Containers → Continue**. Enter a description such as `Infinigame Saves` and the identifier `iCloud.com.mikemcquaid.Infinigame`. Verify the complete spelling on the confirmation screen, click **Register**, then return to the existing App ID’s iCloud configuration and select that container. [Register a container](https://developer.apple.com/help/account/identifiers/create-an-icloud-container/)
4. Click **Continue → Save** and confirm the capability change. Reopen the App ID and check that the Infinigame container is selected. The game already includes the Xcode entitlements. Apple requires fresh provisioning profiles after changing the capability.

#### 2. Renew the three distribution profiles

1. Open **Profiles** on the same team. Select Infinigame’s existing iOS App Store profile. Click **Edit → Generate → Download**. If the profile is absent or cannot be edited, select **+**, choose the distribution type in the table, click **Continue**, select the game’s explicit App ID and the matching certificate, enter a profile name and choose **Generate → Download**. [Open Profiles](https://developer.apple.com/account/resources/profiles/list) · [Regenerate an existing profile](https://developer.apple.com/help/account/provisioning-profiles/edit-download-or-delete-profiles/)
2. Repeat for the **Mac App Store Connect** profile. Use the existing **Apple Distribution** certificate whose private key CI already holds. The installer certificate signs the outer Mac package separately. [App Store profile types](https://developer.apple.com/help/account/provisioning-profiles/create-an-app-store-provisioning-profile/)
3. The direct Mac ZIP requires its own provisioning profile for iCloud. To create the first one, use **Profiles → + → Distribution → Developer ID**. Select the same Infinigame App ID and the existing **Developer ID Application** certificate used for the Mac ZIP. Name the profile and choose **Generate → Download**. For future renewals, open this profile and choose **Edit → Generate → Download**. [Developer ID and advanced capabilities](https://developer.apple.com/help/account/certificates/create-developer-id-certificates/)

| Build | Distribution type | Certificate | Suggested filename in Downloads |
|---|---|---|---|
| iPhone and iPad TestFlight | App Store Connect | Apple Distribution | `Infinigame_App_Store.mobileprovision` |
| Mac TestFlight | Mac App Store Connect | Apple Distribution | `Infinigame_Mac_App_Store.provisionprofile` |
| Mac ZIP | Developer ID | Developer ID Application | `Infinigame_Developer_ID.provisionprofile` |

4. Save the downloads under the filenames above or substitute their actual names below. To inspect a profile on your Mac, run the following command for each file. The application identifier should end in `.com.mikemcquaid.Infinigame`. The iCloud services and container identifier entitlements must allow `CloudKit` and `iCloud.com.mikemcquaid.Infinigame` respectively. Apple can use a wildcard in a profile. CI also checks the exact entitlements in the signed app.

```sh
security cms -D -i "$HOME/Downloads/Infinigame_App_Store.mobileprovision" |
  plutil -extract Entitlements xml1 -o - - | plutil -p -
```

5. On the Mac where you manage GitHub, run the three commands. Each encodes the entire downloaded file and sends it to its own repository secret. The existing signing certificates, passwords and App Store Connect key can be reused while valid. [Infinigame’s Actions secrets](https://github.com/MikeMcQuaid/Infinigame/settings/secrets/actions)

```sh
base64 -i "$HOME/Downloads/Infinigame_App_Store.mobileprovision" |
  gh secret set INFINIGAME_APP_STORE_IOS_PROFILE --repo MikeMcQuaid/Infinigame
base64 -i "$HOME/Downloads/Infinigame_Mac_App_Store.provisionprofile" |
  gh secret set INFINIGAME_APP_STORE_MACOS_PROFILE --repo MikeMcQuaid/Infinigame
base64 -i "$HOME/Downloads/Infinigame_Developer_ID.provisionprofile" |
  gh secret set INFINIGAME_DEVELOPER_ID_MACOS_PROFILE --repo MikeMcQuaid/Infinigame
```

To use the browser, run the relevant `base64 -i "$HOME/Downloads/…"` command with `| pbcopy`. In **Settings → Secrets and variables → Actions → Repository secrets**, edit the matching secret or choose **New repository secret** for the Developer ID profile, paste the clipboard contents and save.

#### 3. Set up the database and deploy its schema

1. Open **CloudKit Console → CloudKit Database** in your browser. Select your team, the container `iCloud.com.mikemcquaid.Infinigame` and **Development**. Under **Schema → Record Types**, select `ExpeditionSlot`, or click **+** and create it if missing. [CloudKit Console](https://icloud.developer.apple.com/) · [Apple’s record type guide](https://developer.apple.com/documentation/cloudkit/inspecting-and-editing-an-icloud-container-s-schema)
2. Check that the record type has a field named `payload` of type **Asset** and one named `deleted` of type **Int64**. Add any missing fields and save the changes. The field names are case-sensitive. [Repository schema](.github/Infinigame.ckdb)
3. Choose **Deploy Schema Changes**, review the additions and click **Deploy**. Switch to **Production** and confirm both fields there. TestFlight and the direct Mac download use Production. [Apple’s schema deployment guide](https://developer.apple.com/documentation/cloudkit/deploying-an-icloud-container-s-schema)

#### 4. Check the pull request and test on two devices

1. Run `script/check-cloud-schema` to check the fields in the repository. The same offline check runs in the PR.
2. Open the PR’s **Checks** tab. **Windows** builds and packages the player. Run `script/test --unity -testCategory PlatformServices` locally to exercise cloud saves and achievements with simulated devices and accounts. **macOS and iOS** signs all three distributions, reads the final game executable’s entitlements, checks its embedded provisioning profile and validates the two TestFlight packages with Apple. After replacing a signing secret, choose **Re-run failed jobs** on the PR run. Every push to `main` notarises the Mac download. Pushes that change the game also upload to TestFlight.
3. To check a real round trip, use a spare slot and the same iCloud account on both devices. Use two development builds before merging or two production builds after distribution. On the Mac, start an expedition and save at a recognisable mission. Return to the slot menu and wait for the iCloud check to finish. Open the same slot on iPhone and verify the mission. Advance on iPhone and check it on Mac. For a conflict, disconnect both devices, advance that same slot independently and reconnect. Select **Choose save copy** and verify that both devices converge. Delete the spare slot on one device and confirm the deletion on the other.

### Register the Game Center achievements

Keep the source images in `ArtSource/Achievements/` under their stable achievement IDs. Refreshing the screenshots in `docs/` should leave the registered artwork unchanged.

1. On a Mac, run `script/game-center` to preview the 22 entries in `Build/Achievements/catalogue.csv` and their square artwork. The first ten are secret story achievements. Each entry is worth 25 points. The CSV includes stable Apple and Steam identifiers.
2. Include the Game Center entitlement in both App Store profiles. Trusted pull requests validate both signed builds. They run `script/game-center --check` against the Apple account using read-only requests, compare existing achievement settings and English wording, check artwork and report what the merge would create. If the app has no Game Center record yet, the check reports the planned first-time setup. Download **Game-Center-preview** from the PR workflow to inspect all 22 images and the CSV. The direct Mac download uses the local collection. [App Store Connect](https://appstoreconnect.apple.com/apps) · [Enabling Game Center on an app version](https://developer.apple.com/help/app-store-connect/configure-game-center/manage-an-app-version-for-game-center/)
3. Each release run on `main` runs `script/game-center --register` after the read-only check. It enables Game Center for the app if needed, creates missing achievements and completes pending artwork uploads. A mismatch with an existing record fails the check for inspection. The App Store Connect API key needs permission to enable Game Center and manage achievements. A PR verifies read access and rehearses every creation using a stand-in for Apple. The first registration on `main` verifies write access. Manual workflow runs perform the read-only check. [Apple’s app enablement API](https://developer.apple.com/documentation/appstoreconnectapi/post-v1-gamecenterdetails) · [CI workflow](https://github.com/MikeMcQuaid/Infinigame/actions/workflows/ci.yml)
4. Review the English (UK) text, images and hidden settings under **Game Center → Achievements**. Enable Game Center on the version you want to test and add the achievements to it. TestFlight uses the same Game Center servers as released games, so a tester’s friends may see their activity. Submit the first achievements together with the app version when ready for public release. For a live check, sign in to the same Game Center account on iPhone and Mac TestFlight, earn an achievement on one device and open **Achievements** on the other. Test the same build signed out to check the separate guest collection. [Testing Game Center](https://developer.apple.com/help/app-store-connect/configure-game-center/overview-of-testing-game-center/) · [Submitting achievements](https://developer.apple.com/help/app-store-connect/manage-submissions-to-app-review/submit-game-center-components/)

### Add the native Mac beta

The repository already has the Unity credentials, App Store Connect API key, certificate bundle and password, and both provisioning profile secrets. The workflow selects `INFINIGAME_APP_STORE_MACOS_PROFILE` for Mac and `INFINIGAME_APP_STORE_IOS_PROFILE` for iPhone and iPad. [Repository secrets](https://github.com/MikeMcQuaid/Infinigame/settings/secrets/actions)

1. **Check the existing certificate bundle.** Import the original `.p12` into an empty keychain and open **My Certificates**. Look for **Apple Distribution** (signs the app) and **3rd Party Mac Developer Installer** (the Mac Installer Distribution identity). Expand each entry to confirm it has a private key. If both are present for your team, use the existing secrets as they are. [Apple’s certificate guide](https://developer.apple.com/help/account/certificates/certificates-overview/) · [Mac signing identities](https://developer.apple.com/documentation/xcode/packaging-mac-software-for-distribution)
2. **If the installer identity is missing**, obtain a **Mac Installer Distribution** certificate, then export it together with the existing Apple Distribution identity and both private keys. Replace `APP_STORE_CERTIFICATES` with the base64-encoded bundle. Update `APP_STORE_CERTIFICATES_PASSWORD` only if the export password changes. [Open Certificates](https://developer.apple.com/account/resources/certificates/list) · [Create a signing request](https://developer.apple.com/help/account/certificates/create-a-certificate-signing-request/) · [Export from Keychain Access](https://support.apple.com/guide/keychain-access/import-and-export-keychain-items-kyca35961/mac)

   ```sh
   base64 -i "$HOME/Downloads/Infinigame_Distribution.p12" |
     gh secret set APP_STORE_CERTIFICATES --repo MikeMcQuaid/Infinigame
   ```

   The Mac export selects a valid installer identity from the imported keychain by its SHA-1 fingerprint. If the signing check reports no valid identity, run `security find-identity -v -p basic /path/to/imported.keychain-db` against your test keychain. Look for `3rd Party Mac Developer Installer` with the team ID from the profile. For an identity missing from the valid list, check its private key, expiry and certificate trust. After correcting the bundle, rerun **macOS and iOS**. [Apple’s installer signing guide](https://developer.apple.com/documentation/xcode/packaging-mac-software-for-distribution)

3. **Enable the Mac platform.** In the existing Infinigame app record, choose **Distribution > Add Platform > macOS** if needed. Use the same bundle ID, `com.mikemcquaid.Infinigame`. If the Public Beta invitation uses device criteria, include Mac. [Open Apps](https://appstoreconnect.apple.com/apps) · [Add a platform](https://developer.apple.com/help/app-store-connect/create-an-app-record/add-platforms/)

### Sign the Mac download for Gatekeeper

Use a **Developer ID Application** certificate from the same Apple team as the TestFlight archive. If MinMaxCal uses that team, reuse its original password-protected `.p12` and export password. You can also export the identity and its private key from **My Certificates** in Keychain Access. [Export from Keychain Access](https://support.apple.com/guide/keychain-access/import-and-export-keychain-items-kyca35961/mac) · [Create a Developer ID certificate](https://developer.apple.com/help/account/certificates/create-developer-id-certificates/)

Set the Developer ID profile and these two certificate secrets in the **Infinigame** repository. Use the path to your exported file in the first command. The second prompts for that file’s password. CI uses the existing `NOTARIZATION_*` secrets to submit the signed app to Apple. [Infinigame repository secrets](https://github.com/MikeMcQuaid/Infinigame/settings/secrets/actions)

```sh
base64 -i "$HOME/Downloads/DeveloperID.p12" |
  gh secret set DEVELOPER_ID_APPLICATION_CERTIFICATE --repo MikeMcQuaid/Infinigame
gh secret set DEVELOPER_ID_APPLICATION_CERTIFICATE_PASSWORD --repo MikeMcQuaid/Infinigame
```

### TestFlight signing secrets

| Secret | Value |
|---|---|
| `NOTARIZATION_KEY` | Contents of the App Store Connect `.p8` private key, as PEM or base64 |
| `NOTARIZATION_KEY_ID` | API key ID |
| `NOTARIZATION_ISSUER_ID` | API issuer ID |
| `APP_STORE_CERTIFICATES` | Base64-encoded `.p12` containing Apple Distribution and, for macOS, Mac Installer Distribution with their private keys |
| `APP_STORE_CERTIFICATES_PASSWORD` | That export's password |
| `INFINIGAME_APP_STORE_IOS_PROFILE` | Base64-encoded iOS App Store profile for this game's bundle identifier |
| `INFINIGAME_APP_STORE_MACOS_PROFILE` | Base64-encoded Mac App Store profile for the same bundle identifier |
| `INFINIGAME_DEVELOPER_ID_MACOS_PROFILE` | Base64-encoded Developer ID profile with the same iCloud container for the direct Mac download |

Both platforms use the same team API key. To replace it, go to **App Store Connect > Users and Access > Integrations > Team Keys**, generate a key with upload access and download its `.p8`. Update the three corresponding `NOTARIZATION_*` secrets together. [Apple’s team API key guide](https://developer.apple.com/help/app-store-connect/get-started/app-store-connect-api/)

If the release reports an invalid key, load the original file directly with `gh secret set NOTARIZATION_KEY < /path/to/AuthKey_KEYID.p8`. The key ID and issuer ID must belong to that key.

## Tester groups

- **Internal testers.** Enable automatic distribution on your internal group in App Store Connect. For a manually managed group, the workflow assigns the build to the sole internal group or the one named by the `TESTFLIGHT_INTERNAL_GROUP` Actions variable. Testers accept the invitation with their App Store Connect account. [Internal testing](https://developer.apple.com/help/app-store-connect/test-a-beta-version/add-internal-testers/)
- **Public testers.** Use the external group that owns the invitation. The default name is **Public Beta**. If its name differs, set the `TESTFLIGHT_PUBLIC_GROUP` Actions variable. Complete the beta test information and review contact using the copy in `TESTFLIGHT.md`. Use a team API key with the App Manager or Admin role to manage testers and submit for review. Testers open the invitation on their device and install Infinigame with TestFlight. [Actions variables](https://github.com/MikeMcQuaid/Infinigame/settings/variables/actions) · [External testing](https://developer.apple.com/help/app-store-connect/test-a-beta-version/invite-external-testers/) · [Join the beta](https://testflight.apple.com/join/1GUH8Zjn)

Once the native macOS build is available to a group, open its **Settings** tab and disable **Test iPhone and iPad apps on Apple silicon Macs**. This keeps Mac testers on the native keyboard-and-mouse build. [Apple’s TestFlight group settings](https://developer.apple.com/help/app-store-connect/test-a-beta-version/test-iphone-and-ipad-apps-on-macs-with-apple-silicon/)

## Protecting main

Require these two **GitHub Actions** checks in the default branch ruleset.

| Required status check | What it verifies |
|---|---|
| `Windows` | Unity builds and packages both the Windows and Steam Deck players. |
| `macOS and iOS` | Signs and validates the macOS and iOS TestFlight packages with Apple, checks tester groups and release notes and builds the Developer ID-signed Mac ZIP. |

Once the checks appear on a PR, open **Settings > Rules > Rulesets > Default Branch** and select the two names above with **GitHub Actions** as the source. Replace the old `platforms / …` checks in the same edit. Remove **Check TestFlight signing** if it is still required. [Default Branch ruleset](https://github.com/MikeMcQuaid/Infinigame/settings/rules/27675799)

For a new ruleset, set enforcement to **Active**, target the default branch and leave the bypass list empty. Enable **Require a pull request before merging** (zero approvals works for a solo maintainer) and **Require branches to be up to date before merging**. PR branches in this repository use the real Unity and Apple credentials. Fork PRs skip the platform jobs because GitHub withholds those secrets. To run these checks for a fork contribution, review the code and open a PR from a repository branch. [GitHub ruleset settings](https://docs.github.com/en/repositories/configuring-branches-and-merges-in-your-repository/managing-rulesets/available-rules-for-rulesets)

## Builds and retries

CI builds and packages the players on trusted PRs, manual runs and every push to `main`. Each successful main run publishes both desktop ZIPs. Unity EditMode and PlayMode tests run locally with `script/test --unity`.

TestFlight publication depends on the difference between the commits at the start and end of the push. Player code, shipped assets, scene and player settings, build dependencies and native plug-ins count. So do the four Markdown files imported into the game (`STORY.md`, `MISSIONS.md`, `FACTIONS.md` and `COLONIES.md`). Documentation, workflow changes, tests and offline asset-authoring tools alone skip TestFlight. Any future Steamworks upload should use the same decision. [Player inputs](script/lib/player-changed)

The **Version** job chooses one build number before either platform starts. It adds one to the highest patch on a release tag, iOS or macOS build number in App Store Connect or number reserved by a main run. Unity supplies the major and minor version. For example, build 62 in the 0.3 series ships as `0.3.62`, and TestFlight shows `0.3.62 (62)`. Each main run saves its number before building, including runs that only publish desktop ZIPs. Retries reuse it. PRs preview the next version and validate the signed packages with App Store Connect.

After upload, the **Distribute** job waits up to 20 minutes per platform for Apple to process the build, assigns tester groups and submits eligible builds for external review using **What to Test** from `TESTFLIGHT.md`. A processing timeout, group assignment error or rejected submission fails the `main` run. Choose **Re-run failed jobs** on that run once the issue clears. After a successful submission, Apple controls the review outcome. Check **Infinigame > TestFlight > Public Beta > Builds** for approval and start testing there if the group uses manual notification. [App Store Connect](https://appstoreconnect.apple.com/apps) · [Apple’s external testing guide](https://developer.apple.com/help/app-store-connect/test-a-beta-version/invite-external-testers/)

For signing or upload failures, inspect the job log with `gh run view RUN_ID --log-failed`. After fixing the cause, choose **Re-run failed jobs** on the original run. GitHub retains its upload record for 90 days. The shared Apple job checks each platform’s saved number, rebuilds only missing binaries and passes accepted builds to the Linux distribution job. If Apple rejected the binary, push the fix to `main` for a new build number. [CI runs](https://github.com/MikeMcQuaid/Infinigame/actions/workflows/ci.yml) · [GitHub workflow reruns](https://docs.github.com/en/actions/how-tos/manage-workflow-runs/re-run-workflows-and-jobs)

## Desktop builds and caching

Each push to `main` builds its tip commit. Once both desktop ZIPs are ready, CI publishes them with the version printed by `script/build-number --version` as both the tag and release title, for example `0.3.55`. If the release contains one non-merge commit since the previous version tag, its full commit message becomes the release notes. For multiple commits, GitHub generates the notes for that range.

The release job uses the original Windows and notarised macOS ZIPs from that run. A retry can finish a draft, skips a published build and keeps newer builds marked as latest. The README links directly to the latest release assets. [Desktop releases](https://github.com/MikeMcQuaid/Infinigame/releases)

Before the first release, enable **Settings > General > Releases > Enable release immutability** to lock the published tags and assets on GitHub. This setting applies to future releases. [GitHub release settings](https://docs.github.com/en/code-security/how-tos/secure-your-supply-chain/establish-provenance-and-integrity/prevent-release-changes)

The release job uses the built-in Actions token. If a queued build or retry returns 403 or 404 because its workflow files differ from the current `main`, set the optional `DESKTOP_RELEASE_TOKEN` secret to a fine-grained token for this repository with **Contents** and **Workflows** write access, then rerun the failed job. [GitHub release API permissions](https://docs.github.com/en/rest/releases/releases#create-a-release)

For the direct Mac download, CI copies the app from the TestFlight archive and replaces its embedded App Store profile with the iCloud-enabled Developer ID profile. It signs Unity’s libraries and plug-ins with Developer ID, then signs the app with the hardened runtime and the entitlements in `.github/macOS.entitlements`. On a same-repository PR or a manual check, CI verifies the signed app and packages the ZIP on the runner. Only a push to `main` submits the app to Apple for notarisation, staples the ticket, checks the staged copy with Gatekeeper and publishes the download. The download can succeed independently of App Store validation or tester distribution. [Apple’s notarisation guide](https://developer.apple.com/documentation/security/notarizing-macos-software-before-distribution)

Windows builds and packages both Windows players in one Unity invocation on Linux. The Apple job can start at the same time on its own runner. TestFlight distribution depends only on the Apple job. macOS and iOS share one Mac runner, editor installation, Bee cache and speech build directory. Each Unity invocation restores its own target’s `Library`. The iOS archive also caches native IL2CPP objects by Unity dependencies, Xcode, SDK, runner image and generated C++ sources. [GameCI caching](https://game.ci/docs/github/builder/#caching) · [GitHub cache access](https://docs.github.com/en/actions/reference/workflows-and-actions/dependency-caching#restrictions-for-accessing-a-cache)

The shared Mac uses GitHub’s `xcode-27` Apple silicon runner, currently in public preview. CI checks the selected iOS device SDK before installing Unity and reads `DTSDKName` from the archived app before validation and upload. Both must report iOS 27 or later. This sets the build SDK independently of the minimum OS on testers’ devices. [Hosted Xcode and SDK versions](https://github.com/actions/runner-images/blob/main/images/macos/xcode-27-arm64-Readme.md)

### Steam Playtest for Windows

A Steamworks app is a product record with a numeric AppID. Register Infinigame as the base game using Steam Direct in a Mac browser. An individual can enrol using their legal name, identity, banking and tax details. Valve charges US$100 or the regional equivalent for the base game. Its child Playtest AppID is free. Testers install from Steam without needing a Windows publisher certificate from you. [Steam Direct onboarding](https://partner.steamgames.com/steamdirect) · [Steam Direct fee](https://partner.steamgames.com/doc/gettingstarted/appfee) · [Steam Playtest](https://partner.steamgames.com/doc/features/playtest)

1. In the base game's **Associated Packages & DLC**, create the Playtest. In its installation settings add two Windows launch options for the shared depot. Use `Infinigame.exe` for desktop and Proton and `Infinigame-VR.exe` for VR. The executables sit alongside each other at the depot root. [Application configuration](https://partner.steamgames.com/doc/sdk/uploading)
2. Build with `script/build-windows` on macOS or download `Infinigame-Windows.zip` from GitHub Releases. Extract the ZIP and point the depot's ContentRoot at the inner `Infinigame` directory. SteamPipe takes the unpacked player files. In the SDK’s ContentBuilder app and depot VDF files, use the **Playtest** AppID and its Windows depot ID. [SteamPipe build scripts](https://partner.steamgames.com/doc/sdk/uploading)
3. On the first Mac upload, run `chmod +x steamcmd` and `bash ./steamcmd.sh` inside `tools/ContentBuilder/builder_osx` to bootstrap SteamCMD, then enter `quit`. From the SDK root run `bash tools/ContentBuilder/builder_osx/steamcmd.sh +login BUILD_ACCOUNT +run_app_build /absolute/path/to/app_build.vdf +quit` to upload the build. A Linux CI runner can use `builder_linux/steamcmd.sh` with the same scripts and player files. Use a build account scoped to this app, complete its initial Steam Guard login interactively and protect its reusable login configuration in CI secrets. The current Actions workflow produces the ZIP. Upload requires your Steamworks IDs and authorised login. [SDK download](https://partner.steamgames.com/downloads/list) · [Automated SteamPipe uploads](https://partner.steamgames.com/doc/sdk/uploading)
4. Assign the build to the Playtest's default branch, submit the required checklists for Valve review, release the Playtest and set it to **Playable**. For a family test, leave store visibility hidden and request Playtest keys. Each tester redeems a key in Steam and receives updates through their library. For public sign-ups, enable the request-access button on the base game's published store page and admit testers in batches. [Steam Playtest release and access](https://partner.steamgames.com/doc/features/playtest)
