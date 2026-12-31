- URL: https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/age-ratings (updated 2026-08-23) ;
  https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/upload-app-packages (updated 2026-12-03) ;
  https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/app-package-requirements (updated 2026-08-24) ;
  https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/add-and-edit-store-listing-info (updated 2026-12-18) ;
  https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/add-additional-information (updated 2026-08-24) ;
  https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/screenshots-and-images (updated 2026-08-24) ;
  https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/manage-submission-options (updated 2026-08-17) ;
  https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/app-certification-process (updated 2026-08-24) ;
  https://learn.microsoft.com/en-us/windows/apps/publish/store-policies (version 7.20, published 2026-09-15)
- Read: 2026-12-30
- Licence: quoted for review (Microsoft Learn)
- Commit: not recorded; read as web pages

For [`store-submission.md`](../store-submission.md): the other pages of a submission, and what happens after it.

## Age ratings

- "The first question asks you to choose the category that best describes your app". Then come questions that depend on it. **The page doesn't list
  them.** `globalratings.com` (its page on how IARC works answered 404, its FAQ names no question) and Google's help didn't either, on the same day.
- "we share your publisher display name and email address with IARC."
- "You are required to answer the questions accurately." "click **Save and generate**". "You can also click **Edit**".

## Packages

- The page takes ".msix, .msixupload, .msixbundle, .appx, .appxupload, and/or .appxbundle". It recommends the upload file; the requirements say so "for UWP apps".
- "if a package targets Windows.Desktop, the **Windows 10/11 Desktop** box will be checked for that package (and you won't be able to check the
  boxes for other device families)."
- "a checkbox where you can indicate whether you want to allow Microsoft to make the app available to any future Windows 10 or Windows 11 device families."
- "Your MSIX and AppX packages don't have to be signed with a certificate rooted in a trusted certificate authority". Whether one without any
  signature is taken, it doesn't say.
- "the Microsoft Store will always use the highest-versioned package". Whoever has a bad version gets the fix only as one "that has a higher version number".
- "Make sure to test your app with the Windows App Certification Kit."

## Store listing

| Field | Rule |
|---|---|
| Description | Required, "up to 10,000 characters of plain text". "Do not include HTML, code snippets, or URLs in the description field." |
| What's new in this version | "If this is the first time you're submitting your app, leave this field blank." 1500 characters |
| Product features | "no more than 200 characters" each, "up to 20 features", "don't add your own bullets" |
| Short description | "keep your short description under 270 characters. The field has a 1000 character limit". "we recommend providing a short description with different text" from the description's |
| Additional system requirements | "up to 11 items for both **Minimum hardware** and **Recommended hardware**", 200 characters each |
| Keywords | "up to 7 keywords with a maximum of 40 characters each, and can use no more than 21 separate words across all". "Avoid brand names (unless they're your own)" |
| Copyright and trademark info | "a 200 character limit" |
| Additional license terms | "Leave this field blank if you want your app to be licensed to customers under the terms of the **Standard Application License Terms**" |
| Developed by | Optional. "The **Published by** field will list the publisher display name associated with your account, whether or not you provide a value" |

## Pictures

- Screenshots: "Only one screenshot (for any device family) is required"; "up to 10 desktop screenshots"; "at least four" suggested; .png, at most 50 MB;
  "**Desktop** 1366 x 768 pixels or larger. Supports 4K images (3840 x 2160)." Caption "in 200 characters or less".
- "Keep critical visuals and text in the top two-thirds". "Don't add additional logos, icons, or marketing messages to your screenshots."
- "1:1 App tile icon (300 x 300 pixels)": "We **strongly recommend** that you provide this image". Without it "the Store will use the image from
  your app package". Poster art and box art are for games: "This does not apply to apps."
- 16:9 Super hero art, 1920 x 1080 or 3840 x 2160: "must not include the product's title or other text". "Avoid showing your app's UI, and do not use
  any device-specific imagery."
- Trailers: optional, up to 15; MOV or MP4, 1920 x 1080, at most 2 GB, "60 seconds or less" recommended; a .png of 1920 x 1080 and a title.
  "They are shown at the top of your app's Store listing (as long as you include a 16:9 Super hero art image)."

## Submission options

- "**Don't publish this submission until I select Publish now**". "After your submission passes certification, you can publish it by selecting **Publish now**".
- Notes: "If we can't fully test your submission, it may fail certification." "Be succinct". "you can include the URL to a page with more info".
  "customers of your app won't see these notes". They should hold "The date you're entering the notes". The page names no limit of characters.
- Restricted capabilities: "tell us why your app needs to declare the capability and how it is used."

## Certification and after it

- "up to three business days". After it, "customers will be able to see the app's listing within 15 minutes" on average.
- The tests are security, "Technical compliance is tested by the Windows App Certification Kit", and content.
- "Once this phase has begun [Publishing], you can no longer cancel your submission or change its release date."

## Policies that weren't saved before (7.20)

- 10.1.1: "The value proposition of your product must be clear during the first run experience." "Your product should be listed in the most appropriate category".
- 10.1.3: search terms must "Not exceed seven", "Be relevant to your product", "Not include pricing terms", "Not use other product titles".
- 10.14: "Company accounts must be used for organizations, businesses, and any person acting in relation to their trade or profession. Individual
  accounts are usually appropriate for a single developer working on their own."
- 11.11.2: "You are responsible for ensuring that the age rating information for your product remains accurate".
