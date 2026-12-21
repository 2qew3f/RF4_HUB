#Requires -Version 7.2
# Run after scripts/build.ps1 -Channel stable. Use a test-only source host
# with a lower product version and the real, unmodified desktop ZIP.
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$v = ([xml](Get-Content -Raw (Join-Path $repo 'Directory.Build.props'))).Project.PropertyGroup.Version
$work = Join-Path $repo ('artifacts/qa/update-' + [guid]::NewGuid().ToString('N'))
$app = Join-Path $work 'RF4-Hub'
$exe = Join-Path $app 'RF4Hub.exe'
$zip = Join-Path $work "RF4-Hub-Desktop-v$v-win-x64.zip"
$source = Join-Path $repo "dist/RF4-Hub-v$v-win-x64.zip"
New-Item -ItemType Directory -Path $work | Out-Null
Write-Host "Portable restart test: $work"
Copy-Item -LiteralPath $source -Destination $zip
$hash = (Get-FileHash -LiteralPath $zip).Hash.ToLowerInvariant()
if ($hash -ne (Get-Content -Raw -LiteralPath "$source.sha256").Split(' ')[0]) { throw 'Wrong package digest' }
Set-Content -LiteralPath "$zip.sha256" -Value "$hash  $([IO.Path]::GetFileName($zip))"
[IO.Compression.ZipFile]::ExtractToDirectory($zip, $work)
$expected = (Get-FileHash -LiteralPath $exe).Hash

# Compile the file selection and test driver only into the disposable old
# host. Do not add a command-line switch to the shipping application.
@'
<Project>
  <ItemGroup Condition="'$(MSBuildProjectName)' == 'RF4Hub'">
    <Compile Include="$(MSBuildThisFileDirectory)Driver.cs" />
  </ItemGroup>
</Project>
'@ | Set-Content -LiteralPath "$work/driver.targets"
@'
using System.Text.Json;
namespace Rf4Hub;
internal sealed partial class HubForm
{
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void DriveUpdate()
    {
        if (Environment.GetCommandLineArgs().Length == 1 &&
            Environment.GetEnvironmentVariable("RF4HUB_RESTART_TEST") == AppContext.BaseDirectory)
            Application.Idle += Once;
    }

    private static async void Once(object? sender, EventArgs args)
    {
        if (Application.OpenForms.OfType<HubForm>().FirstOrDefault() is not {} form) return;
        Application.Idle -= Once;
        var root = Path.GetDirectoryName(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar))!;
        try
        {
            var package = Directory.GetFiles(root, "RF4-Hub-Desktop-*.zip").Single();
            var version = form.updates.LocalVersion(package);
            Guard.Require(Program.CanUpdate && Program.BesideHub(form.vault.Root), "Not a private portable install");
            for (int i = 0; i < 300; i++)
            {
                await Task.Delay(50);
                if (form.view.CoreWebView2 is not {} core ||
                    await core.ExecuteScriptAsync("!!document.querySelector('#main header') && !pending.size") != "true") continue;
                form.picks.Add(package);
                var input = JsonSerializer.Serialize(new { path = package, version });
                File.WriteAllText(Path.Combine(root, "before.txt"), Disk.Sha(Path.Combine(form.vault.Root, "library.json")));
                await core.ExecuteScriptAsync("confirmHubUpdate(" + input + ")");
                Guard.Require(await core.ExecuteScriptAsync("""
                    (() => {
                      const confirm = dlg.querySelector('[data-action=accept]')
                      if (!dlg.open || !confirm) return false
                      confirm.click()
                      return job?.action === 'installHub' && pending.has(job.id)
                    })()
                    """) == "true", "Update confirmation did not start an install request");
                while (!form.WindowClosed)
                {
                    await Task.Delay(100);
                    if (form.WindowClosed) return;
                    var result = await core.ExecuteScriptAsync("job?.action === 'installHub' ? null : dlg.textContent");
                    Guard.Require(result == "null", "Unexpected early update response: " + result);
                }
                return;
            }
            throw new TimeoutException();
        }
        catch (Exception e) when (!form.WindowClosed)
        {
            File.WriteAllText(Path.Combine(root, "failed.txt"), e.ToString());
            Environment.ExitCode = 1;
            form.Close();
        }
    }
}
'@ | Set-Content -LiteralPath "$work/Driver.cs"
dotnet publish "$repo/app/RF4Hub.csproj" -c Release -p:RestoreLockedMode=true -p:DebugType=None -p:DebugSymbols=false `
    "-p:ArtifactsPath=$work/build" "-p:CustomAfterMicrosoftCommonTargets=$work/driver.targets" `
    -p:InformationalVersion=0.0.1+restart-test -p:IncludeSourceRevisionInInformationalVersion=false -o "$work/old" -v:q
if ($LASTEXITCODE) { throw 'Test host publish failed' }
Copy-Item -LiteralPath "$work/old/RF4Hub.exe" -Destination $exe -Force
$start = [Diagnostics.ProcessStartInfo]::new($exe)
$start.UseShellExecute = $false
$start.WorkingDirectory = $app
$start.WindowStyle = 'Hidden'
$start.Environment['RF4HUB_RESTART_TEST'] = "$app\"
$start.Environment.Remove('WEBVIEW2_USER_DATA_FOLDER') | Out-Null
$old = [Diagnostics.Process]::Start($start)
$result = Join-Path $app 'Config/last-update.json'
try {
    if (!$old.WaitForExit(60000) -or $old.ExitCode) {
        Get-Content "$work/failed.txt" -ErrorAction SilentlyContinue
        throw 'Source host did not exit cleanly'
    }
    for ($i = 0; $i -lt 1200 -and !(Test-Path $result); $i++) { Start-Sleep -Milliseconds 50 }
    $report = Get-Content -LiteralPath $result -Raw | ConvertFrom-Json
    if ($report.result -ne 'installed' -or $report.version -ne $v) { throw 'Update failed' }
    for ($i = 0; $i -lt 300 -and (Test-Path $result); $i++) { Start-Sleep -Milliseconds 50 }
    $new = @(Get-Process RF4Hub -ErrorAction SilentlyContinue | Where-Object Path -eq $exe)
    if ($new.Count -ne 1 -or $new[0].Id -eq $old.Id -or (Test-Path $result) -or
        (Get-FileHash $exe).Hash -ne $expected -or
        (Get-FileHash "$app/Library/library.json").Hash -ne (Get-Content "$work/before.txt") -or
        (Test-Path "$app/.rf4-update-*/transaction.json")) { throw 'Restart or library verification failed' }
    "Installed $v. PID $($old.Id) -> $($new[0].Id). New bridge consumed hubResult. EXE and library hashes verified." |
        Tee-Object -FilePath "$work/success.txt"
} finally {
    foreach ($process in (Get-Process RF4Hub -ErrorAction SilentlyContinue | Where-Object Path -eq $exe)) {
        if (!$process.CloseMainWindow() -or !$process.WaitForExit(15000)) { throw "Close failed in $app" }
    }
    $old.Dispose()
}
