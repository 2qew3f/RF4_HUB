using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.InteropServices;

namespace Rf4Hub;

// GetActiveTcpListeners alone includes everybody's sockets. Match the owner of
// each IPv4 or dual-stack listener to a process in this world before trusting the controller.
internal static class ListenerOwners
{
    [DllImport("iphlpapi.dll")]
    private static extern uint GetExtendedTcpTable(IntPtr ptr, ref int size, bool order, int family, int table, int reserved);

    internal static HashSet<(int Port,int Pid)> Read(bool wildcardOnly = false, bool requireComplete = false)
    {
        HashSet<(int,int)> result = [];
        if (!OperatingSystem.IsWindows()) return result;
        foreach (int family in new[]{2,23})
            if (!ReadFamily(family) && requireComplete) return [];
        return result;

        bool ReadFamily(int family)
        {
            int stride = family==2 ? 24 : 56;
            int size = 0;
            for (int attempt=0;attempt<4;attempt++)
            {
                var p = size == 0 ? IntPtr.Zero : Marshal.AllocHGlobal(size);
                try
                {
                    int available=size;
                    var code=GetExtendedTcpTable(p,ref size,false,family,3,0);
                    if (code==122 && size is > 0 and < 16777216) continue;
                    if (code!=0 || available<4) break;
                    int count=Marshal.ReadInt32(p);
                    if (count<0 || count>(available-4)/stride) break;
                    for (int i=0;i<count;i++)
                    {
                        int start=4+stride*i;
                        if (wildcardOnly && (family==2 ? Marshal.ReadInt32(p,start+4)!=0 :
                            Marshal.ReadInt64(p,start)!=0 || Marshal.ReadInt64(p,start+8)!=0)) continue;
                        int row=start+(family==2?0:12);
                        int port=Marshal.ReadByte(p,row+8)*256+Marshal.ReadByte(p,row+9);
                        result.Add((port,Marshal.ReadInt32(p,start+stride-4)));
                    }
                    return true;
                }
                finally { if (p!=IntPtr.Zero) Marshal.FreeHGlobal(p); }
            }
            return false;
        }
    }
}

public sealed partial class Vault
{
    private string RoomRoot(string id) => Combine(WorldPath(id),"hub-runtime","room");
    private void PrepareRoom(World world, ProcessStartInfo start, Work work)
    {
        var folder=RoomRoot(world.Id);
        Disk.NoLinks(folder);
        if (!Directory.Exists(folder))
        {
            var tmp=folder+"-"+NewId();
            try
            {
                var signer=Combine(CompatibilityBin,"join-config-key.exe");
                Disk.NoLinks(signer);
                InitializeIdentity(tmp, signer,work);
                Directory.Move(tmp,folder);
            }
            finally { if (Directory.Exists(tmp)) Disk.Remove(GetDirectoryName(tmp)!,tmp); }
        }
        foreach (var (setting,name) in new[]{("CERT","server.crt"),("KEY","server.key"),("JOIN_CONFIG_KEY","join-config.key")})
        {
            var path=Combine(folder,"certs",name);
            Disk.NoLinks(path);
            Require(File.Exists(path),"房间身份文件不完整，请恢复原来的房间备份。");
            start.Environment["RF4_GATEWAY_"+setting]=path;
        }
        // A published default JWT key must not authorize new management calls.
        if (start.Environment.ContainsKey("RF4_HUB_ROOM")) start.Environment["RF4_ADMIN_JWT_SECRET"]=Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
    }

    private (string World,int Admin,long Started,string Token)? roomAccess;
    private static readonly HttpClient RoomClient=new(new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false,UseCookies=false})
        {Timeout=TimeSpan.FromSeconds(6),MaxResponseContentBufferSize=1<<20};

    internal async Task<object> Room(string id,string command,string user,string password,string endpoint,Work work)
    {
        var cancel=work.Token;
        var live=Runtime();
        Require(live.WorldId==id && live.Ready && live.Lan,"请先开启局域网服务。");
        var admin=Processes().FirstOrDefault(p=>p.Name=="admin" && CI.Equals(p.Path,Combine(WorldPath(id),"server","bin","admin.exe")));
        Require(admin!=null && ListenerOwners.Read().Contains((8080,admin.Id)),"无法确认当前房间的管理服务。");
        using var proc=Process.GetProcessById(admin.Id);
        var stamp=proc.StartTime.ToUniversalTime().Ticks;
        string auth=roomAccess is { } last && last.World==id && last.Admin==admin.Id && last.Started==stamp ? last.Token : "";
        async Task<JsonElement> Call(string path,object? body=null)
        {
            Require(!proc.HasExited && ListenerOwners.Read().Contains((8080,admin.Id)),"管理服务已变化，请重新登录。");
            using var message=new HttpRequestMessage(body==null?HttpMethod.Get:HttpMethod.Post,"http://127.0.0.1:8080/api/"+path);
            if (body!=null) message.Content=JsonContent.Create(body);
            if (auth!="") message.Headers.Authorization=new("Bearer",auth);
            using var response=await RoomClient.SendAsync(message,cancel);
            if (response.StatusCode==HttpStatusCode.Unauthorized) {roomAccess=null;throw new HubError("管理账号或密码不正确，或授权已过期。");}
            Require(response.StatusCode!=HttpStatusCode.NotFound,"此服务版本只支持普通账号邀请，请使用兼容邀请。");
            Require(response.IsSuccessStatusCode,path=="accounts"?"账号创建失败，请换一个英文或数字账号。":"无法完成邀请，请检查玩家账号是否已启用。");
            return await response.Content.ReadFromJsonAsync<JsonElement>(cancel);
        }
        if (command=="roomLogin")
        {
            auth="";
            auth=(await Call("login",new {username=user,password})).GetProperty("token").GetString()!;
            Require(!string.IsNullOrEmpty(auth),"管理登录未成功。");
            roomAccess=(id,admin.Id,stamp,auth);
        }
        if (auth=="") return new {login=true};
        var summary=await Call("room");
        if (command=="roomCreate")
        {
            Require(password == "" || Encoding.UTF8.GetByteCount(password) is >= 6 and <= 64 && !password.Any(char.IsControl),
                "玩家密码需为 6 至 64 个字节，留空则使用一次性邀请。");
            await Call("accounts",new {username=user,password=password == "" ?
                Convert.ToHexString(RandomNumberGenerator.GetBytes(24)) : password});
        }
        if (command is "roomInvite" or "roomRevoke" or "roomPlay")
        {
            bool revoke=command=="roomRevoke";
            Require(command!="roomInvite" || LanInvitations(id).Contains(endpoint),"网络地址已变更，请重新选择。");
            Require(command!="roomPlay" || live.Status=="launcher","请先退出游戏并等待连接关闭。");
            var reply=await Call("room/invite",new {username=user,revoke});
            if (revoke) return new {revoked=true};
            var ticket=reply.GetProperty("ticket").GetString();
            Require(ticket is {Length:64} && ticket.All(char.IsAsciiHexDigit),"邀请未生成。");
            if (command=="roomPlay") return Login(id,work,account:reply.GetProperty("account").GetString()!,ticket:ticket);
            return new {invitation=string.Join("|",endpoint,reply.GetProperty("account").GetString(),ticket,
                reply.GetProperty("expires").GetInt64(), State.Base(State.World(id).Setup.BaseId).Version)};
        }
        var accounts=(await Call("accounts")).EnumerateArray().Where(x=>x.GetProperty("status").GetString()=="active")
            .Select(x=>x.GetProperty("username").GetString()).ToArray();
        return new {accounts,online=summary.GetProperty("online").GetInt32(),known=summary.GetProperty("known").GetBoolean(),routes=LanInvitations(id)};
    }
}
