- URL: https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/create-app-submission (updated 2026-08-24) ;
  https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/price-and-availability (updated 2026-12-16) ;
  https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/visibility-options (updated 2026-08-28) ;
  https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/market-selection (updated 2026-04-04) ;
  https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/schedule-pricing-changes (updated 2026-08-17) ;
  https://learn.microsoft.com/en-us/windows/apps/publish/create-customer-groups (updated 2025-08-21) ;
  https://learn.microsoft.com/en-us/windows/apps/publish/distribute-lob-apps-to-enterprises (updated 2026-10-14) ;
  https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/enter-app-properties (updated 2026-12-03) ;
  https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/categories-and-subcategories (updated 2026-05-27) ;
  https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/support-info (updated 2026-04-21) ;
  https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/product-declarations (updated 2026-04-09) ;
  https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/system-requirements (updated 2026-04-21) ;
  https://learn.microsoft.com/en-us/windows/apps/design/accessibility/accessibility-in-the-store (updated 2026-03-26)
- Read: 2026-12-30
- Licence: quoted for review (Microsoft Learn)
- Commit: not recorded; read as web pages

For [`store-submission.md`](../store-submission.md): the pages "Pricing and availability" and "Properties" of a submission.

## The order (create app submission)

- "From the Product release section, click on **Start submission**." "You don't have to work on these sections in the order listed here."
- Pages: Pricing and availability, Properties, Age ratings, Packages, Store listings, Submission options. Then "**Submit for certification**".
- Required on the first page: Markets ("Default: All possible markets"), Audience ("Default: Public audience"), Discoverability, Schedule, Base price.

## Audience (visibility options)

- "If you submit a product with this option set to **Public audience**, you can't choose **Private audience** in a later submission."
- "the app will not be discoverable or available to anyone other than people in the group(s) you specify", "even if they were able to
  type in its Store listing URL".
- "The account required here is a *personal* Microsoft account, not a work or school account."
- "**Make this product public on**": "After the date and time that you select, all future submissions will use **Public audience**."
- The link for testers is under App identity: "**URL if your app is only visible to certain people (requires authentication)**".
- "Unless you choose an option in **Discoverability** that prevents it, people in your private audience will be able to find your app by searching".
- "You won't be able to configure release dates in the Schedule section".
- "Other selections you make will apply to people in this audience." The page's example is the price.
- "if you remove someone who was in the group and previously downloaded your app, they will still be able to use the app, but they won't
  get any updates".
- Reviews by the private audience "won't be published in your app's Store listing, even after your submission is moved to **Public audience**".
- Discoverability, default: "Make this product available and discoverable in the Store". "If you select **Private audience**, your
  **Discoverability** selections only apply to people in your private audience."
- "Make this product available but not discoverable in the Store": "your app **can't be found in the Store through search, browsing, or curated
  experiences**. However, the app's Store listing **remains accessible through a direct link**."
- With it, one of two must be chosen. "**Direct link only: Any customer with a direct link to the product's listing can download it, except on Windows
  8.x.**" Or "**Stop acquisition**", where only who had it before or has a promotional code can download it.
- "Making an app not discoverable does **not** prevent it from being found or downloaded." "In some cases, external tools or automated processes may
  also discover these URLs." The page's tip for "a small, controlled audience": "do **not** use this option", but Private audience.
- From private to public: a new submission, and "your app may go through an additional certification process".
- "**Make app unavailable**": "within a few hours it will no longer be visible in the Store, and no new customers will be able to get it".

## Known user groups (create customer groups)

- "expand **Engage** in the left navigation menu and then select **Customer groups**", "**Create new group**", "**Group name**", "**Known user group**".
- "You must include at least one email address, with a maximum of 10,000."
- "You cannot remove a known user group from Partner Center (or change its name) after it's been created, but you can edit its membership at any time."
- "it may take up to 30 minutes for membership changes to be implemented. You don't need to publish a new submission".

## Markets (market selection)

- "By default, all markets are selected. You can unselect individual markets to exclude them, or you can click **Unselect all** and then add
  individual markets". Under **Markets**: **Show options**.
- "if someone already has your app in a certain market, and you later remove that market, the people who already have the app in that market can
  continue to use it, but they won't get the updates you submit".
- "a checkbox that lets you indicate whether to offer your app in any market that the Store may add in the future."
- "It is your responsibility to meet any local legal requirements".
- The page's list has all 27 member states of the EU, and as markets of their own Åland Islands, French Guiana, Guadeloupe, Martinique,
  Mayotte, Réunion and Saint Martin (French Part). It also has Iceland, Liechtenstein, Norway, Switzerland and the United Kingdom.
- The page doesn't say how the Store finds out which market somebody is in.

## Price

- "You can set the **Base price** to **Free**, or you can choose an available price tier". "By default, **No free trial** is selected".
- "You can also schedule price changes". The pages read don't say what a change from free to paid means for people who already have the app.
- Organizational licensing: "**Make my app available to organizations with Store-managed (online) licensing and distribution** option is a legacy
  setting." It and the offline one "apply to apps that you publish publicly". Offline "is unchecked by default".

## Category

- "If you publish the app in the Games category, you won't be able to pick a different category in a new submission". Others can be changed.
- Utilities + tools: "Apps which assist user in solving problems or completing specific tasks"; examples "file manager, calculators, ... remote controls".
  Subcategories: Backup + manage, File managers.
- Multimedia design: "Apps which provide tools for creating or editing graphics, art, design"; examples "image editing, painting tools, sketchbooks".
  Subcategories: Illustration + graphic design, Music production, Photo + video production.

## Support info

- "you must indicate whether or not your app accesses, collects, or transmits any personal information. If you answer **Yes**, a privacy policy is required."
- "If we detect that your packages declare capabilities that could allow personal information to be accessed ... we will mark this question as **Yes**".
- Website: "This URL must point to a page on your own website". Support contact: a URL "or an email address".
- Phone number and address: "generally not displayed to customers browsing the Store (though it may be shared with applicable authorities when
  required by law)". "This is optional for individual developers."

## Product declarations

"three of these declarations are checked by default". The page describes two of them as such: alternate drives, and OneDrive.

- "This product allows users to make purchases, but does not use the Microsoft Store commerce system". Under it: "If your app does not use
  Microsoft Commerce, tick this box." That doesn't fit the title for an app that sells nothing.
- "This product has been tested to meet accessibility guidelines": "You should only check this box if you have done all of the following items":
  accessible names; keyboard navigation; 4.5:1 text contrast and not colour alone; "Used accessibility testing tools, such as Inspect or AccChecker";
  "Verified the app's key scenarios from end to end using ... Narrator, Magnifier, On Screen Keyboard, High Contrast, and High DPI."
  "Don't list your app as accessible unless you have specifically engineered and tested it for that purpose."
- "Customers can install this product to alternate drives or removable storage": "checked by default".
- "**Windows can include this product's data in automatic backups to OneDrive**": "checked by default". "If you want to prevent your app's data from
  being included in automated backups, uncheck this box."
- "This product supports pen and ink input": "Select this option if your app supports pen input or digital ink, such as: Drawing or handwriting with a stylus".
- "This product incorporates generative AI features": "if your app includes generative AI capabilities".

Accessibility in the Store: declaring it "adds the **Accessible** tag to your app's description".

## System requirements

"This section is optional. If you leave it blank, no additional hardware requirements are published". Minimum hardware: "This won't prevent people from
downloading your app". The page names memory, DirectX, video memory, graphics and processor, and lists nothing else.
