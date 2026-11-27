param(
    [string] $OutputPath = (Join-Path $PSScriptRoot 'Daybook.exe'),
    [version] $Version = '1.0.0'
)

$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$references = @(
    (Join-Path $framework 'WPF\PresentationFramework.dll')
    (Join-Path $framework 'WPF\PresentationCore.dll')
    (Join-Path $framework 'WPF\WindowsBase.dll')
    (Join-Path $framework 'System.Xaml.dll')
    (Join-Path $framework 'System.Runtime.Serialization.dll')
    (Join-Path $framework 'System.Drawing.dll')
    (Join-Path $framework 'System.Windows.Forms.dll')
)
$arguments = @('/nologo', '/target:winexe', '/optimize+', '/codepage:65001', ('/out:' + $OutputPath))
$icon = Join-Path $PSScriptRoot 'Daybook.ico'
$arguments += ('/win32icon:' + $icon), ('/resource:' + $icon + ',Daybook.ico')
$arguments += $references | ForEach-Object { '/reference:' + $_ }
$arguments += (Join-Path $PSScriptRoot 'Daybook.cs')

$versionSource = Join-Path $env:TEMP ('Daybook-Version-' + [guid]::NewGuid().ToString('N') + '.cs')
$fileVersion = [version]::new($Version.Major, $Version.Minor, [Math]::Max(0, $Version.Build), [Math]::Max(0, $Version.Revision))
try {
    [IO.File]::WriteAllText($versionSource, @"
using System.Reflection;
[assembly: AssemblyTitle("Daybook")]
[assembly: AssemblyProduct("Daybook")]
[assembly: AssemblyVersion("$fileVersion")]
[assembly: AssemblyFileVersion("$fileVersion")]
[assembly: AssemblyInformationalVersion("$($fileVersion.ToString(3))")]
"@)
    & (Join-Path $framework 'csc.exe') @arguments $versionSource
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
finally {
    if (Test-Path -LiteralPath $versionSource) { Remove-Item -LiteralPath $versionSource }
}
