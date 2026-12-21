using static Rf4Hub.Guard;
namespace Rf4Hub;

internal sealed partial class HubForm
{
    private HubPackage? prepared;
    private CancellationTokenSource? backgroundStop;
    private bool transferred, restartForUpdate, closeAfterDownload;
    private void StopBackground()
    {
        backgroundStop?.Cancel();
        if (restartForUpdate) return;
        prepared?.Discard();
        prepared=null;
    }
    private bool AutoInstall => vault.State.Preferences is { LocalResourcesOnly:false, CheckUpdates:true, InstallUpdates:true };
    private void UpdateIdle()
    {
        Require(Program.CanUpdate,"请从完整解压的便携版更新。");
        Require(vault.IdleForHubUpdate(), "请先关闭游戏和本地服务，再更新 Hub。");
    }
    private bool checkingUpdate;
    private async Task<HubUpdate> CheckUpdate(bool manual)
    {
        Require(!checkingUpdate && !installingHub && !restartForUpdate,"请先等待当前任务完成。");
        updates.Mirror = vault.State.Preferences.UpdateMirror;
        checkingUpdate=true;
        backgroundStop?.Cancel();
        var stage=prepared;
        try
        {
            var lookup=await Task.Run(()=>updates.Check(manual || stage!=null));
            if (stage!=null && !terminating &&
                !await updates.StillPublished(stage.Version,stage.PublishedSha,lookup) && prepared==stage)
            {
                StopBackground();
                if (lookup.Status=="available" && lookup.Latest==stage.Version)
                    return lookup with { Status="changed" };
            }
            return lookup;
        }
        finally { checkingUpdate=false; }
    }

    private bool FinishUpdate()
    {
        if (backgroundStop!=null && !restartForUpdate)
        {
            closeAfterDownload=true;
            backgroundStop.Cancel();
            return false;
        }
        if (checkingUpdate || prepared==null || !restartForUpdate && (reloadRequired || !AutoInstall)) return true;
        try
        {
            UpdateIdle();
            PortableUpdate.Start(prepared,restartForUpdate,safeTheme,mirror:vault.State.Preferences.UpdateMirror);
            transferred=true;
            return true;
        }
        catch (Exception ex)
        {
            if (!restartForUpdate) return true;
            restartForUpdate=false;
            prepared.Discard();
            prepared=null;
            MessageBox.Show(this,Error(ex),"RF4 Hub",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            return false;
        }
    }

    private async Task<bool> StageBackground(string version)
    {
        if (checkingUpdate || !Program.CanUpdate || !AutoInstall || backgroundStop!=null || restartForUpdate || installingHub) return false;
        updates.Mirror = vault.State.Preferences.UpdateMirror;
        if (prepared?.Version==version) return true;
        using var stop=new CancellationTokenSource();
        backgroundStop=stop;
        var store=vault;
        try
        {
            prepared?.Discard();
            prepared=null;
            var stage=await Task.Run(()=>updates.Prepare(AppContext.BaseDirectory,version,null,new Work(null,stop.Token)));
            if (terminating || stop.IsCancellationRequested || vault!=store || !AutoInstall)
            {
                stage.Discard();
                return false;
            }
            prepared=stage;
            return true;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { return false; }
        finally
        {
            backgroundStop=null;
            if (closeAfterDownload && !terminating)
            {
                closeAfterDownload=false;
                BeginInvoke(Close);
            }
        }
    }

    private object? LastUpdate()
    {
        if (!Program.CanUpdate) return null;
        try
        {
            var path=Path.Combine(Program.Profile,"last-update.json");
            if (!File.Exists(path)) return null;
            Disk.NoLinks(path);
            var info=Disk.Read<System.Text.Json.JsonElement>(path,512);
            File.Delete(path);
            return info.GetProperty("result").GetString() switch
            {
                "installed" => "installed", "withdrawn" => "withdrawn", _ => "rollback"
            };
        }
        catch { return null; }
    }

    private bool installingHub;
    private async Task InstallUpdate(string version,string? local,Work work)
    {
        Require(!checkingUpdate,"请先等待当前任务完成。");
        updates.Mirror = vault.State.Preferences.UpdateMirror;
        UpdateIdle();
        backgroundStop?.Cancel();
        if (local!=null || prepared?.Version!=version)
        {
            prepared?.Discard();
            prepared=null;
            prepared=await Task.Run(()=>updates.Prepare(AppContext.BaseDirectory,version,local,work));
        }
        try
        {
            await Task.Yield();
            work.Token.ThrowIfCancellationRequested();
            UpdateIdle();
            restartForUpdate=true;
        }
        catch
        {
            prepared?.Discard();
            prepared=null;
            throw;
        }
    }
}
