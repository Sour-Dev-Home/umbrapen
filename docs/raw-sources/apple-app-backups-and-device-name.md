- URL: https://developer.apple.com/library/archive/documentation/FileManagement/Conceptual/FileSystemProgrammingGuide/FileSystemOverview/FileSystemOverview.html ;
  https://developer.apple.com/tutorials/data/documentation/uikit/uidevice/name.json
- Read: 2026-12-25 (through a page reader that returns quoted text)
- Licence: quoted for review (Apple Inc.)
- Commit: n/a

## Excerpts

Application Support on iOS (archived guide):
> In iOS, the contents of this directory are backed up by iTunes and iCloud.
> You can exclude files from the backup by calling -[NSURL setResourceValue:forKey:error:] using the
> NSURLIsExcludedFromBackupKey key.

`UIDevice.name`, "iOS 16 and later": "Generic device name".
> To access the user-assigned device name through this property in iOS 16 and later, your app must meet certain
> criteria and be assigned an entitlement.
