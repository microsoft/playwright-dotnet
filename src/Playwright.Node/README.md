# Microsoft.Playwright.Node

Each `Microsoft.Playwright.Node.<platform>` package has the [Node.js](https://nodejs.org) binary of one platform. `Microsoft.Playwright.Node` has no binary, it depends on the packages of all platforms. The version of the packages is the version of Node.js.

[Microsoft.Playwright](https://www.nuget.org/packages/Microsoft.Playwright) depends on `Microsoft.Playwright.Node`, so you do not install these packages yourself. The build copies only the binary that your project needs to the output directory.

## Download fewer packages

With the .NET SDK 9.0.200 or newer, a project can skip the packages that it does not need. NuGet does not download them. Add the items below to the `Directory.Build.props` file next to your solution, because each project that uses Playwright needs them, also through a project reference.

### Only the current platform

```xml
<Project>
  <PropertyGroup>
    <RestoreEnablePackagePruning>true</RestoreEnablePackagePruning>
  </PropertyGroup>
  <ItemGroup>
    <PrunePackageReference Include="Microsoft.Playwright.Node.win-x64;Microsoft.Playwright.Node.linux-x64;Microsoft.Playwright.Node.linux-arm64;Microsoft.Playwright.Node.osx-x64;Microsoft.Playwright.Node.osx-arm64" Version="99999.0.0" />
    <PrunePackageReference Remove="Microsoft.Playwright.Node.$(NETCoreSdkPortableRuntimeIdentifier)" />
  </ItemGroup>
</Project>
```

If you build for another platform, for example for a Linux container on Windows, keep the package of that platform too: add a line with `Remove="Microsoft.Playwright.Node.linux-x64"`.

With a NuGet lock file (`packages.lock.json`), use the same list of packages on every machine. A locked restore fails when the lists are different.

### Windows on Arm

There is no separate package for `win-arm64`: Playwright uses the `win-x64` package there. The recipe above skips that package on Windows on Arm, so keep it explicitly. Add this line after the other `PrunePackageReference` items:

```xml
<PrunePackageReference Remove="Microsoft.Playwright.Node.win-x64" Condition="'$(NETCoreSdkPortableRuntimeIdentifier)' == 'win-arm64'" />
```

### Your own Node.js

```xml
<Project>
  <PropertyGroup>
    <RestoreEnablePackagePruning>true</RestoreEnablePackagePruning>
  </PropertyGroup>
  <ItemGroup>
    <PrunePackageReference Include="Microsoft.Playwright.Node" Version="99999.0.0" />
  </ItemGroup>
</Project>
```

Then set the `PLAYWRIGHT_NODEJS_PATH` environment variable to the full path of your Node.js executable. Playwright is tested only with the version of Node.js in these packages.
