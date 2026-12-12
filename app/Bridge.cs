using System.Text.Json;
using System.Diagnostics;
using Microsoft.Web.WebView2.Core;
using static Rf4Hub.Guard;

namespace Rf4Hub;

internal sealed partial class HubForm
{
    private (Vault Vault,string Id,ChangeSet Plan)? preview;
    private (Vault Vault, TransferRequest Request, string Stamp)? transferPreview;
    private object Model()
    {
        var db = vault.State;
        var saveIds = db.Worlds.Where(x => vault.HasSave(x.Id)).Select(x => x.Id).ToArray();
        return new
        {
            db,
            systemLanguage = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName,
            root = vault.Root,
            bundledMods = vault.BundledMods(),
            localClient = vault.HasLocalClient(),
            portable = Program.BesideHub(vault.Root),
            beside = Program.DefaultRoot,
            reserve = Disk.ReserveBytes,
            ofcm = new { api = Vault.OfcmVersion, stock = Vault.EnhancedSourceVersion, buildSpace = Vault.BuildSpace },
            available = new DriveInfo(Path.GetPathRoot(vault.Root)!).AvailableFreeSpace,
            current = vault.Runtime(),
            saveIds,
            diagnostics = db.Worlds.ToDictionary(w => w.Id, w => vault.Diagnostics(w.Id)),
            downloadSize = vault.DownloadSize(),
            partials = db.Releases.Select(r => new { r.Tag, r.Bytes, received = vault.PartialSize(r) }).Where(x => x.received > 0).ToArray(),
            version = Application.ProductVersion?.Split('+')[0]
        };
    }
    private static string Error(Exception e) => e switch
    {
        HubError => e.Message,
        OperationCanceledException => "任务已停止，已完成的备份与下载进度将保留。",
        UnauthorizedAccessException => "文件没有访问权限，请检查是否选中了受保护或被占用的目录。",
        HttpRequestException => "无法连接 GitHub。保留已有资料，可以稍后重试或导入本地文件。",
        FileNotFoundException f => "缺少文件：" + Path.GetFileName(f.FileName),
        DirectoryNotFoundException => "目录已移动，请重新定位。",
        InvalidDataException => "压缩包损坏或格式不支持。",
        IOException => "文件读写失败，请检查可用空间及文件占用。",
        System.ComponentModel.Win32Exception => "无法启动所需的程序，请检查安装路径和权限。",
        JsonException or InvalidOperationException or KeyNotFoundException or ArgumentException => "资料格式不符合要求，检查版本和输入后重试。",
        _ => "操作未完成，请查看本机诊断记录。"
    };
    private object Report(string id)
    {
        var w = vault.State.World(id);
        var rt = vault.Runtime();
        return new
        {
            version = Application.ProductVersion?.Split('+')[0],
            created = Now(),
            negotiation = vault.LatestNegotiation(id),
            diagnostics = vault.Diagnostics(id),
            profile = vault.ExportPlan(w.Setup),
            processes = rt.WorldId == id ? rt.Active : [],
            portsInUse = rt.Conflicts,
            backupCount = vault.State.Backups.Count(x => x.WorldId == id),
            events = vault.State.Events.Where(x => x.WorldId == id).Take(15).Select(x => new { x.Task, x.When, x.State }).ToArray()
        };
    }

    private (string WorldId, object Report)? previewReport;
    private ScanResult? lastScan;
    private async void Receive(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (terminating || e.Source != Origin + "/index.html")
            return;
        string request = "", action = "", world = "";
        bool started = false;
        try
        {
            var message = e.WebMessageAsJson;
            Require(message.Length < 2 << 20, "请求过大。");
            using var doc = JsonDocument.Parse(message);
            var root = doc.RootElement;
            request = root.GetProperty("id").GetString()!;
            action = root.GetProperty("action").GetString()!;
            var a = root.GetProperty("args");
            string Text(string key, string def = "") => a.TryGetProperty(key, out var x) ? x.GetString() ?? def : def;
            bool Flag(string key) => a.TryGetProperty(key, out var x) && x.GetBoolean();
            T Read<T>(string key) => a.GetProperty(key).Deserialize<T>(Disk.Json) ?? throw new HubError("请求信息不完整。");
            world = Text("id");
            string id = world;
            var token = request;
            void Result(object? value) => Send(new
            {
                type = "result",
                id = token,
                result = value
            });
            if (action == "cancel")
            {
                operation?.Cancel();
                Result(true);
                return;
            }
            Require(operation == null, "请先等待当前任务完成。");
            switch (action)
            {
                case "pick":
                    Result(Pick(Text("kind")));
                    return;
                case "profile":
                    Result(SaveAs(vault.ExportPlan(vault.State.World(id).Setup, Flag("settings")), true));
                    return;
                case "report":
                    previewReport = (id, Report(id));
                    Result(previewReport.Value.Report);
                    return;
                case "copyFeedback":
                    var feedback = Text("feedback");
                    Require(feedback.Length is > 0 and <= 24000, "反馈摘要过长，请改用导出。");
                    Clipboard.SetText(feedback);
                    Result(true);
                    return;
                case "exportReport":
                    Require(previewReport?.WorldId == id, "请先预览诊断摘要。");
                    Result(SaveAs(previewReport!.Value.Report, false));
                    return;
                case "negotiation":
                    Result(vault.LatestNegotiation(id));
                    return;
                case "focusLogin":
                    vault.FocusLogin(id);
                    Result(true);
                    return;
                case "returnGame":
                    vault.ReturnToGame(id);
                    Result(true);
                    return;
                case "admin":
                    operation = new CancellationTokenSource();
                    started = true;
                    var snapshot = await vault.Controller(id, operation.Token);
                    Require(snapshot.PathMatches && snapshot.RegionMatches && snapshot.AdminReady,
                        "请等待本环境的管理后台就绪，并确认控制中心的路径和区域。");
                    if (adminWindow is { IsDisposed: false } panel && panel.WorldId == id)
                    {
                        if (panel.WindowState == FormWindowState.Minimized)
                            panel.WindowState = FormWindowState.Normal;
                        panel.Activate();
                    }
                    else
                    {
                        adminWindow?.Close();
                        adminWindow = new AdminWindow(vault.State.World(id), () => vault.Focus(id));
                        adminWindow.Show(this);
                    }
                    Result(true);
                    return;
                case "focus":
                    vault.Focus(id);
                    Result(true);
                    return;
                case "open":
                    string target = Text("kind") switch
                    {
                        "library" => vault.Root,
                        "world" => vault.WorldPath(vault.State.World(id).Id),
                        "logs" => Path.Combine(vault.WorldPath(vault.State.World(id).Id), "server", "logs"),
                        "recovery" => Path.Combine(vault.Root, "recovery"),
                        "reports" => Path.Combine(vault.Root, "reports"),
                        "client" => Path.Combine(vault.WorldPath(vault.State.World(id).Id), "client"),
                        "server" => Path.Combine(vault.WorldPath(vault.State.World(id).Id), "server"),
                        "community" => vault.State.Community.Single(x => x.Id == id).Repo,
                        "ofcm" => "https://github.com/OpenFisherCommunity/OFCM",
                        "ofcl" => "https://github.com/OpenFisherCommunity/OFCL",
                        "ss" => "https://github.com/OpenFisherCommunity/rf4_server_simulator/releases",
                        _ => throw new HubError("未知入口。")
                    };
                    Require(Vault.ValidRepo(target) || Directory.Exists(target), "该目录还未生成。");
                    Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
                    Result(true);
                    return;
                case "switchRoot":
                    var path = Flag("beside") ? Program.DefaultRoot : Chosen(Text("path"));
                    if (!Flag("beside") && !Program.BesideHub(path) && !File.Exists(Path.Combine(path, ".hub")))
                        path = Path.Combine(path, "RF4 Hub Library");
                    if (!CI.Equals(vault.Root, path))
                    {
                        Require(vault.Runtime().WorldId == null, "请先关闭当前资料库中的游戏及服务。");
                        Require(!Disk.Inside(vault.Root, path) && !Disk.Inside(path, vault.Root), "新旧资料库不能相互嵌套。");
                        var replacement = new Vault(path);
                        try
                        {
                            Program.SaveLocation(replacement.Root);
                        }
                        catch { replacement.Dispose(); throw; }
                        adminWindow?.Close();
                        vault.Dispose();
                        vault = replacement;
                        picks.Clear();
                        previewReport = null;
                        lastScan = null;
                        liveJson = null;
                        previousLive = null;
                    }
                    Result(Model());
                    return;
            }
            operation = new CancellationTokenSource();
            started = true;
            var progress = new Progress<ProgressUpdate>(p =>
            {
                if (!terminating && operation != null)
                    Send(new
                    {
                        type = "progress",
                        id = token,
                        data = p
                    });
            });
            var work = new Work(((IProgress<ProgressUpdate>)progress).Report, operation.Token);
            string? optional(string key) => Text(key).Length > 0 ? Chosen(Text(key)) : null;
            var result = await Task.Run<object?>(async () =>
            {
                async Task<Setup> Resolved()
                {
                    var setup=Read<Setup>("setup");
                    if (!Vault.NeedsPreparation(setup)) return setup;
                    if (preview is not {} p || p.Vault!=vault || p.Id!=id ||
                        JsonSerializer.Serialize(p.Plan.Proposed,Disk.Json)!=JsonSerializer.Serialize(setup,Disk.Json))
                        throw new HubError("选择已变化，请重新预览。");
                    return await vault.Provision(p.Plan,id,work);
                }
                switch (action)
                {
                    case "state":
                        return Model();
                    case "controller":
                        return await vault.Controller(id, work.Token);
                    case "scan":
                        lastScan = null;
                        return lastScan = vault.Scan(optional("path") ?? "", Flag("backup"), optional("manifest"), work, optional("server"));
                    case "rescan":
                        var from = vault.State.Externals.Single(x => x.Id == id).Check;
                        lastScan = null;
                        return lastScan = vault.Scan(from.Directory, from.WithBackup, from.Depot, work, from.RootServer);
                    case "register":
                        return vault.Register(lastScan ?? throw new HubError("请重新检查目录。"), Text("name"));
                    case "base":
                        return vault.ImportBase(lastScan ?? throw new HubError("请先检查目录。"), work, Flag("linked"));
                    case "changeStorage":
                        return vault.ChangeStorage(id, Flag("linked"), optional("path"), work);
                    case "relink":
                        return vault.Relink(id, Chosen(Text("path")), work);
                    case "forget":
                        vault.Forget(id);
                        break;
                    case "verifyBase":
                        return vault.VerifyBase(id, work);
                    case "optimize":
                        return vault.Optimize(id, work);
                    case "refresh":
                        return await vault.Releases(work);
                    case "modAssets":
                        return await vault.FindModAssets(id, work);
                    case "acquireMod":
                        return await vault.AcquireMod(id, Read<Vault.ModAsset>("asset"), work);
                    case "community":
                        return await vault.RefreshCommunity(work);
                    case "download":
                        return await vault.Download(Text("tag"), work);
                    case "server":
                        return vault.ImportServer(Chosen(Text("path")), work);
                    case "autoFramework":
                        return vault.PrepareClient(work);
                    case "framework":
                        return vault.ImportFramework(Chosen(Text("path")), work);
                    case "mod":
                        return vault.ImportMod(Chosen(Text("path")), work);
                    case "build":
                        return await vault.BuildEnhanced(id, optional("go"), work);
                    case "readPlan":
                        return vault.ResolvePlan(Disk.Read<SharePlan>(Chosen(Text("path")), 1048576));
                    case "resolve":
                        return vault.ResolvePlan(Read<SharePlan>("profile"));
                    case "plan":
                        preview=null;
                        var plan=await vault.PreviewInstall(Read<Setup>("setup"),id,optional("componentPath"),work);
                        preview=(vault,id,plan);
                        return plan;
                    case "transferPlayers":
                        transferPreview = null;
                        return vault.TransferPlayers(Read<TransferRequest>("transfer"), work);
                    case "previewTransfer":
                        transferPreview = null;
                        var requestPlan = Read<TransferRequest>("transfer");
                        var transfer = vault.PreviewTransfer(requestPlan, work);
                        transferPreview = (vault, requestPlan, transfer.Stamp);
                        return transfer;
                    case "applyTransfer":
                        if (transferPreview is not { } reviewed || reviewed.Vault != vault || reviewed.Stamp != Text("stamp"))
                            throw new HubError("请先重新检查迁移方案。");
                        transferPreview = null;
                        return vault.ApplyTransfer(reviewed.Request, reviewed.Stamp, Text("confirmation"), work);
                    case "create":
                        return vault.Create(Text("name"), Read<int>("cover"), await Resolved(), work,
                        Text("clone"), Text("restore"), Text("external"));
                    case "edit":
                        return vault.EditWorld(id, Text("name"), Read<int>("cover"), Flag("pinned"), Flag("archived"));
                    case "enqueue":
                        vault.Enqueue(id, await Resolved());
                        break;
                    case "dequeue":
                        vault.Dequeue(id);
                        break;
                    case "apply":
                        return vault.Change(id, await Resolved(), work);
                    case "undo":
                        return vault.Undo(id, work);
                    case "login":
                        return vault.Login(id, work);
                    case "stop":
                        return vault.StopEnvironment(id, work);
                    case "start":
                        return vault.Start(id, work);
                    case "repair":
                        return vault.Repair(id, work);
                    case "verify":
                        vault.CheckWorld(id, work, true);
                        break;
                    case "backup":
                        return vault.Backup(id, work);
                    case "checkBackup":
                        vault.CheckBackup(id, work);
                        break;
                    case "removeWorld":
                        vault.RemoveWorld(id, Text("name"), work);
                        break;
                    case "removeBackup":
                        vault.RemoveBackup(id, Text("name"));
                        break;
                    case "removeSnapshot":
                        vault.ForgetSnapshot(id);
                        break;
                    case "release":
                        vault.ReleaseItem(id);
                        break;
                    case "settings":
                        vault.Preferences(Read<Preferences>("prefs"));
                        break;
                    case "compactAssets":
                        vault.CompactAssets();
                        return vault.MeasureSpace(work);
                    case "measure":
                        return vault.MeasureSpace(work);
                    case "clear":
                        vault.ClearDownloads();
                        break;
                    default:
                        throw new HubError("此操作不受支持。");
                }
                return true;
            });
            Result(result);
        }
        catch (Exception ex)
        {
            if (started)
            {
                try
                {
                    vault.Reload();
                    if (action is not ("state" or "plan" or "resolve"))
                    {
                        if (action == "verify" && ex is not OperationCanceledException && vault.State.Worlds.Find(x => x.Id == world) is { } failed)
                            vault.State.Worlds[vault.State.Worlds.IndexOf(failed)] = failed with
                            {
                                Problem = Error(ex)
                            };
                        vault.Commit(action, Error(ex), world, ex is OperationCanceledException ? "cancelled" : "error");
                    }
                    File.WriteAllText(Path.Combine(vault.Root, "reports", "last-error.log"),
                        $"{DateTime.Now:O} {action} {ex.GetType().Name}\n{ex.StackTrace}");
                }
                catch (IOException) { }
            }
            Send(new
            {
                type = "error",
                id = request,
                error = Error(ex)
            });
        }
        finally { if (started) { operation?.Dispose(); operation = null; } }
    }
}
