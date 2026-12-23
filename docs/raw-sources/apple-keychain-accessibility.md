- URL: https://developer.apple.com/tutorials/data/documentation/security/ksecattraccessiblewhenunlockedthisdeviceonly.json ;
  https://developer.apple.com/tutorials/data/documentation/security/restricting-keychain-item-accessibility.json ;
  https://developer.apple.com/tutorials/data/documentation/security/ksecattrsynchronizable.json
- Read: 2026-12-23
- Licence: quoted for review (Apple developer documentation)
- Commit: n/a

## Excerpts (verbatim)

`kSecAttrAccessibleWhenUnlockedThisDeviceOnly`:
> The data in the keychain item can be accessed only while the device is unlocked by the user.

> This is recommended for items that need to be accessible only while the application is in the foreground. Items with
> this attribute do not migrate to a new device. Thus, after restoring from a backup of a different device, these items
> will not be present.

Restricting keychain item accessibility:
> If the attribute ends with the string ThisDeviceOnly, the item can be restored to the same device that created a
> backup, but it isn’t migrated when restoring another device’s backup data.

> Always use the most restrictive option that makes sense for your app.

`kSecAttrSynchronizable`:
> If the key is not supplied, or has a value of kCFBooleanFalse, then no synchronizable items are added or returned.

> Items stored or obtained using the kSecAttrSynchronizable key may not also specify a kSecAttrAccessible value that is
> incompatible with syncing (namely, those whose names end with ThisDeviceOnly).

## Not found on these pages
- Whether a Keychain item stays when an app is updated, or after it is deleted and installed again.
