# Plugin source

Build with the .NET SDK 8 against the installed game:

    dotnet build plugin/Plugin -c Release -p:GameDir="<folder of Nuclear Option>"

The game's and BepInEx's own DLLs are only referenced. Name, version and GUID come from `mod.json`.
