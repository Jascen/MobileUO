#!/bin/bash
# build-ios.sh <Xcode project folder> <folder with Python.xcframework> <version> <output, without .ipa>
# Builds the iOS app from the project that Unity made. With IOS_CERTIFICATE_BASE64 (a .p12 file), IOS_CERTIFICATE_PASSWORD and
# IOS_PROVISIONING_PROFILE_BASE64 the app is signed and can be installed. Without them this only shows that everything builds.
set -euo pipefail

project=$1 python=$2 version=$3 output=$4
work=$(mktemp -d)
keychain=$work/build.keychain-db

finish() {
    [ -f "$keychain" ] && security delete-keychain "$keychain"
    rm -rf "$work"
}
trap finish EXIT

# iOS only allows digits and dots here. The build number has its own place
/usr/libexec/PlistBuddy -c "Set :CFBundleShortVersionString $version" "$project/Info.plist"

xcodebuild archive -quiet -project "$project/Unity-iPhone.xcodeproj" -scheme Unity-iPhone -configuration Release -sdk iphoneos \
    -destination generic/platform=iOS -archivePath "$work/app.xcarchive" "MOBILEUO_PYTHON=$python" CODE_SIGNING_ALLOWED=NO

mkdir -p "$work/ipa/Payload" "$(dirname "$output")"
cp -R "$work/app.xcarchive/Products/Applications/"*.app "$work/ipa/Payload/"
app=$(echo "$work"/ipa/Payload/*.app)
signed=-unsigned

if [ -n "${IOS_CERTIFICATE_BASE64:-}" ] && [ -n "${IOS_PROVISIONING_PROFILE_BASE64:-}" ]; then
    signed=
    password=$(uuidgen)
    security create-keychain -p "$password" "$keychain"
    security set-keychain-settings "$keychain"
    security unlock-keychain -p "$password" "$keychain"
    base64 --decode <<< "$IOS_CERTIFICATE_BASE64" > "$work/certificate.p12"
    security import "$work/certificate.p12" -k "$keychain" -P "${IOS_CERTIFICATE_PASSWORD:-}" -T /usr/bin/codesign
    security set-key-partition-list -S apple-tool:,apple: -s -k "$password" "$keychain" > /dev/null
    identity=$(security find-identity -v -p codesigning "$keychain" | sed -n 's/^ *1) \([0-9A-F]*\) .*/\1/p')

    base64 --decode <<< "$IOS_PROVISIONING_PROFILE_BASE64" > "$app/embedded.mobileprovision"
    security cms -D -i "$app/embedded.mobileprovision" > "$work/profile.plist"
    plutil -extract Entitlements xml1 -o "$work/entitlements.plist" "$work/profile.plist"

    # From the inside out: every framework, Python's included, and then the app with what its profile allows
    find "$app/Frameworks" -maxdepth 1 \( -name '*.framework' -o -name '*.dylib' \) -print0 |
        xargs -0 -n 1 codesign --force --keychain "$keychain" --sign "$identity"
    codesign --force --keychain "$keychain" --sign "$identity" --entitlements "$work/entitlements.plist" "$app"
    codesign --verify --deep --strict "$app"
fi

(cd "$work/ipa" && zip -qry app.ipa Payload)
mv "$work/ipa/app.ipa" "$output$signed.ipa"
echo "Built $output$signed.ipa"
