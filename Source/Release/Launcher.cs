using System;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
[assembly: AssemblyVersion("2.0.1.2")]
[assembly: AssemblyInformationalVersion("2.0.0-beta.1.2")]

namespace DotAbyssLite
{
    internal sealed class Launcher:Form
    {
        const string product="DotAbyss Lite 2.0   ·   Beta 1.2";
        const string stamp="DotAbyssLite2/preview-1";
        const string warning="离线客户端请勿打开或保存设置。音量、帧率等请在正式客户端修改。";
        const string gameExe="ドットアビスX.exe";
        static readonly string here=Path.GetDirectoryName(Application.ExecutablePath);
        static readonly Color ink=Color.FromArgb(21,49,71), muted=Color.FromArgb(72,94,106), teal=Color.FromArgb(19,105,111);
        readonly Panel body=new Panel();
        readonly Label status;
        readonly ProgressBar progress;
        bool busy;
#if SETUP
        readonly TextBox game=new TextBox(), root=new TextBox();
        readonly CheckBox agree=new CheckBox();
#endif
        Label Caption(Control panel,string text,int x,int y,int width,int height,int size,Color color,bool strong=false)
        {
            var label=new Label { Text=text,Bounds=new Rectangle(x,y,width,height),BackColor=Color.Transparent,
                TextAlign=ContentAlignment.MiddleLeft,Font=new Font("Microsoft YaHei UI",size,strong?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel),
                ForeColor=color,AutoEllipsis=true,UseMnemonic=false };
            panel.Controls.Add(label);
            return label;
        }
        Button ActionButton(Control panel,string text,int x,int y,int w,int h,bool primary,EventHandler action)
        {
            var button=new Button{Text=text, Bounds=new Rectangle(x,y,w,h), BackColor=primary?teal:Color.FromArgb(222,233,236),
                ForeColor=primary?Color.White:ink,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,
                Font=new Font("Microsoft YaHei UI",14,FontStyle.Bold,GraphicsUnit.Pixel)};
            button.FlatAppearance.BorderSize=0;
            button.Click+=action;
            panel.Controls.Add(button);
            return button;
        }
        public Launcher()
        {
            Text=product+"    /    Windows x64    /    1.21.0";
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            FormBorderStyle=FormBorderStyle.FixedSingle;
            StartPosition=FormStartPosition.CenterScreen;
            MaximizeBox=false;
            AutoScaleMode=AutoScaleMode.None;
            BackColor=Color.FromArgb(243,246,248);
            ClientSize=new Size(692,534);
            Controls.Add(new Skyline{Bounds=new Rectangle(0,0,692,99)});
            body.Bounds=new Rectangle(20,110,652,316);
            Controls.Add(body);
#if SETUP
            Text=product+"    /    安装、更新与卸载";
            Caption(body,"选择正式游戏目录",4,0,164,28,16,ink,true);
            Caption(body,"安装前，请先在正式游戏内用「一键下载」下载全部资源并退出游戏。",176,0,473,28,13,teal,true);
            Field(game,31);
            Caption(body,"安装位置    /    英文路径，更新请选择原安装目录",4,73,630,27,16,ink,true);
            Field(root,104);
            root.Text=SuggestedRoot();
            Caption(body,"仅支持 X 版 1.21.0。请预留 2.3 GiB，首次联网获取约 59 MiB 依赖。",4,143,648,30,13,muted);
            Caption(body,"支持 Beta 1 和 1.1 原位置更新。更新、修复和卸载均保留存档。正式目录只读。",4,173,646,26,13,muted);
            agree.Text="已阅读并接受随附运行库许可，同意获取并校验第三方组件。";
            agree.Font=new Font("Microsoft YaHei UI",13,FontStyle.Regular,GraphicsUnit.Pixel);
            agree.Bounds=new Rectangle(6,209,484,32);
            body.Controls.Add(agree);
            ActionButton(body,"查看许可",507,207,135,35,false,(s,e)=>Terms());
            ActionButton(body,"卸载",6,260,110,43,false,async(s,e)=>await Install(true));
            ActionButton(body,"安装、更新或修复",442,260,200,43,true,async(s,e)=>await Install(false));
#else
            string[] keys={"story","gacha","battle"};
            string[] names={"剧情回放","抽卡模拟","战斗演练"};
            string[] hints={"F7  选段    F8  跳过    F10  去马赛克","F8  打开抽卡界面","F6  打开演练面板"};
            Caption(body,"本机离线模式",6,1,244,31,17,ink,true);
            Caption(body,"1.21.0    /    独立偏好，游戏退出后可切换模式",304,2,343,30,13,muted);
            for(int i=0;i<3;i++){
                var row=new Panel{Bounds=new Rectangle(4,44+i*79,644,69),BackColor=Color.White};
                body.Controls.Add(row);
                Caption(row,names[i],19,7,128,54,18,ink,true);
                Caption(row,hints[i],150,7,311,54,14,muted);
                int idx=i;
                ActionButton(row,"启动"+names[i].Substring(0,2),495,13,130,43,true,
                             async(s,e)=>await Execute(here,keys[idx]));
            }
            Caption(body,"首次启动需生成插件。正式服更新后，如需刷新离线数据，请用安装器原位置更新。",6,281,640,28,13,muted);
#endif
            Caption(this,warning,24,428,646,28,14,Color.FromArgb(140,75,28),true);
            progress=new ProgressBar{Bounds=new Rectangle(25,466,642,5),Style=ProgressBarStyle.Continuous};
            Controls.Add(progress);
            status=Caption(this,"就绪",25,476,642,48,13,ink);
#if !SETUP
            if(!Installed(here)){
                body.Enabled=false;
                status.Text="安装未完成。请关闭本窗口，用 Beta 1.2 安装器选择原位置，点击「安装、更新或修复」。";
                status.ForeColor=Color.FromArgb(150,65,22);
            }
#endif
            FormClosing+=(s,e)=>{if(busy && e.CloseReason==CloseReason.UserClosing){
                e.Cancel=true; status.Text="请等待任务完成，若游戏正在运行请先正常退出游戏。"; }};
        }

        static string Quote(string s){return "\""+(s.EndsWith("\\")?s+".":s)+"\"";}
        static void Require(bool ok,string error){if(!ok)throw new IOException(error);}
        static bool Installed(string path)
        {
            foreach(var name in new[]{".lite2-owner","installation.json","files.json",@"Library\Local\master.dat",
                                       @"Library\Local\catalog.bin",@"Library\Local\catalog.bin.hash",
                                       @"Program\Runtime\python.exe",@"Program\App\main.py"})
                if(!File.Exists(Path.Combine(path,name)))return false;
            return true;
        }
        static string PathCheck(string text)
        {
            string p=text.Trim().TrimEnd('\\');
            Require(Regex.IsMatch(p,@"^[a-zA-Z]:\\[a-zA-Z0-9_-]+(?:\\[a-zA-Z0-9_-]+)*$") &&
                    p.Length<=78 && string.Equals(Path.GetFileName(p),"DotAbyssLite2",StringComparison.OrdinalIgnoreCase),
                    @"请选择英文安装路径，例如 D:\DotAbyssLite2。仅支持英文字母、数字、下划线和连字符，不含空格。");
            for(var d=new DirectoryInfo(p);d!=null;d=d.Parent)
                if(d.Exists)Require((d.Attributes & FileAttributes.ReparsePoint)==0,"不支持目录链接。");
            return p;
        }
        void SetBusy(bool value)
        {
            busy=value; body.Enabled=!value;
            progress.Style=value?ProgressBarStyle.Marquee:ProgressBarStyle.Continuous;
            progress.Value=value?0:100;
        }
        void Failed(Exception e)
        {
            status.Text="操作未完成。"+e.Message;
            MessageBox.Show(this,e.Message,product,MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
        async Task Run(string path,string args)
        {
            var cmd=new ProcessStartInfo(Path.Combine(path,@"Program\Runtime\python.exe"),
                @"-IBS -u -X utf8 Program\App\main.py "+args){
                WorkingDirectory=path,CreateNoWindow=true,UseShellExecute=false,
                RedirectStandardOutput=true,RedirectStandardError=true,
                StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
            using(var p=Process.Start(cmd)){
                var errors=p.StandardError.ReadToEndAsync();
                string line,last="";
                while((line=await p.StandardOutput.ReadLineAsync())!=null){
                    if(line.Length>0)status.Text=last=line;
                }
                var err=await errors;
                await Task.Run(()=>p.WaitForExit());
                if(p.ExitCode!=0)throw new IOException(last.StartsWith("未完成")?last:
                    "组件运行失败，请用安装器修复。"+err.Substring(Math.Max(0,err.Length-240)));
            }
        }
        async Task Execute(string path,string args)
        {
            if(busy)return;
            SetBusy(true);
            status.Text="正在校验文件，请稍候…";
            try{await Run(PathCheck(path),args);}
            catch(Exception e){Failed(e);}
            finally{SetBusy(false);}
        }
#if SETUP
        static string SuggestedRoot()
        {
            foreach(var drive in DriveInfo.GetDrives()){
                var p=Path.Combine(drive.Name,"DotAbyssLite2");
                try{if(drive.DriveType==DriveType.Fixed && File.Exists(Path.Combine(p,".lite2-owner")) &&
                       File.ReadAllText(Path.Combine(p,".lite2-owner"))==stamp)return p;}catch(IOException){}
                catch(UnauthorizedAccessException){}
            }
            foreach(string disk in new[]{"D:\\","E:\\","C:\\"}){
                try{var drive=new DriveInfo(disk);if(drive.IsReady && drive.DriveType==DriveType.Fixed && drive.AvailableFreeSpace>2500000000L)
                    return disk+"DotAbyssLite2";}catch(IOException){}
            }
            return @"C:\DotAbyssLite2";
        }
        void Field(TextBox box,int y)
        {
            box.Font=new Font("Segoe UI",16,FontStyle.Regular,GraphicsUnit.Pixel);
            box.Bounds=new Rectangle(6,y+3,523,31);
            body.Controls.Add(box);
            ActionButton(body,"浏览…",538,y,104,34,false,(s,e)=>{
                using(var f=new FolderBrowserDialog{Description=box==game?"选择包含日文游戏 EXE 的目录":"选择安装位置，将自动添加 DotAbyssLite2",
                        ShowNewFolderButton=box!=game}){
                    if(f.ShowDialog(this)==DialogResult.OK){
                        var p=f.SelectedPath;
                        if(box==root && !Path.GetFileName(p).Equals("DotAbyssLite2",StringComparison.OrdinalIgnoreCase))
                            p=Path.Combine(p,"DotAbyssLite2");
                        box.Text=p;
                    }
                }
            });
        }
        static Stream Resource(string name){return Assembly.GetExecutingAssembly().GetManifestResourceStream(name);}
        void Terms()
        {
            using(var w=new Form{Text="组件来源与许可",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(660,460)})
            using(var stream=new StreamReader(Resource("terms"),Encoding.UTF8)){
                w.Controls.Add(new TextBox{Dock=DockStyle.Fill,ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,
                    Text=stream.ReadToEnd().Replace("\r","").Replace("\n","\r\n"),Font=new Font("Microsoft YaHei UI",10)});
                w.ShowDialog(this);
            }
        }
        static string Digest(Stream input)
        {
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
        }
        static void VerifyBackend(string root)
        {
            using(var payload=Resource("payload"))
            using(var zip=new ZipArchive(payload,ZipArchiveMode.Read)){
                foreach(var ent in zip.Entries){
                    if(!ent.FullName.StartsWith("Program/"))continue;
                    var p=Path.Combine(root,ent.FullName);
                    Require(File.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0,"请先修复安装，再执行卸载。");
                    for(var d=new DirectoryInfo(Path.GetDirectoryName(p));d!=null && d.FullName!=root;d=d.Parent)
                        Require((d.Attributes&FileAttributes.ReparsePoint)==0,"不支持目录链接。");
                    using(var a=ent.Open())using(var b=File.OpenRead(p))
                        Require(Digest(a)==Digest(b),"运行组件有变化，请先修复安装。");
                }
            }
        }
        static void Extract(string root,bool remove)
        {
            using(var payload=Resource("payload"))
            using(var zip=new ZipArchive(payload,ZipArchiveMode.Read)){
                foreach(var ent in zip.Entries){
                    var p=Path.GetFullPath(Path.Combine(root,ent.FullName));
                    Require(p.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase) &&
                        (ent.FullName=="DotAbyssLite.exe"||ent.FullName.StartsWith("Program/")||ent.FullName=="使用说明.txt"),"组件路径错误");
                    for(var d=new DirectoryInfo(Path.GetDirectoryName(p));d!=null && d.FullName!=root;d=d.Parent)
                        if(d.Exists)Require((d.Attributes&FileAttributes.ReparsePoint)==0,"请勿使用链接安装组件");
                    if(File.Exists(p)){
                        Require((File.GetAttributes(p)&FileAttributes.ReparsePoint)==0,"安装位置存在链接文件");
                        bool same;
                        using(var a=ent.Open())using(var b=File.OpenRead(p))same=Digest(a)==Digest(b);
                        if(remove){if(same)File.Delete(p);continue;}
                        if(same)continue;
                    }
                    if(remove)continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(p));
                    string tmp=p+"."+Guid.NewGuid().ToString("N")+".tmp";
                    try{
                        using(var input=ent.Open())using(var dst=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write))input.CopyTo(dst);
                        using(var a=ent.Open())using(var b=File.OpenRead(tmp))Require(Digest(a)==Digest(b),"解压校验失败");
                        if(File.Exists(p))File.Replace(tmp,p,null);else File.Move(tmp,p);
                    } finally {if(File.Exists(tmp))File.Delete(tmp);}
                }
                if(remove){
                    foreach(var ent in zip.Entries){
                        for(var d=new DirectoryInfo(Path.GetDirectoryName(Path.Combine(root,ent.FullName)));d!=null && d.FullName!=root;d=d.Parent)
                            if(d.Exists && d.GetFileSystemInfos().Length==0)d.Delete();
                    }
                }
            }
        }
        static void ValidateSource(string src,string path)
        {
            Require(Path.IsPathRooted(src) && File.Exists(Path.Combine(src,gameExe)),"请选择包含日文游戏 EXE 的正式游戏根目录。");
            Require(!(src+"\\").StartsWith(path+"\\",StringComparison.OrdinalIgnoreCase) &&
                    !(path+"\\").StartsWith(src+"\\",StringComparison.OrdinalIgnoreCase),"请将离线环境安装到游戏目录以外。");
            using(var reader=new StreamReader(Resource("body"),Encoding.UTF8)){
                string row;
                while((row=reader.ReadLine())!=null){
                    string name=row.Substring(65),file=Path.Combine(src,name);
                    Require(File.Exists(file),"正式游戏缺少文件，请核对目录或用官方客户端修复。"+name);
                    using(var f=File.OpenRead(file))
                        Require(Digest(f)==row.Substring(0,64),"仅支持 X 版 1.21.0。此文件内容不匹配，请检查版本或替换过的文件。"+name);
                }
            }
        }
        async Task Install(bool remove)
        {
            if(busy)return;
            try {
                string path=PathCheck(root.Text),owner=Path.Combine(path,".lite2-owner");
                string src=game.Text.Trim().TrimEnd('\\');
                bool known=File.Exists(owner)&&File.ReadAllText(owner)==stamp;
                Require(!Directory.Exists(path)||known||Directory.GetFileSystemEntries(path).Length==0,"目录中有其他文件，请换用空目录。");
                if(remove){
                    Require(known,"未找到此版本的安装记录。");
                    if(MessageBox.Show(this,"卸载 "+path+" 中本工具登记的程序文件？存档和设置将保留。",product,
                         MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
                }else{
                    Require(agree.Checked,"请先阅读并同意运行库许可。");
                    Require(src.Length>0,"请选择正式游戏目录。");
                    src=Path.GetFullPath(src).TrimEnd('\\');
                    Require(new DriveInfo(Path.GetPathRoot(path)).AvailableFreeSpace>=2300L*1024*1024,"请预留 2.3 GiB 可用空间。");
                }
                SetBusy(true);
                status.Text="正在验证并准备组件…";
                await Task.Run(()=>{
                    if(!remove)ValidateSource(src,path);
                    if(!known){
                        Directory.CreateDirectory(path);
                        using(var f=new FileStream(owner,FileMode.CreateNew,FileAccess.Write)){
                            var bytes=Encoding.ASCII.GetBytes(stamp);f.Write(bytes,0,bytes.Length);
                        }
                    }
                    if(remove)VerifyBackend(path);else Extract(path,false);
                });
                await Run(path,remove?"remove":"install "+Quote(src)+" "+Quote(here));
                if(remove)await Task.Run(()=>Extract(path,true));
                else {
                    Require(Installed(path),"安装未完成，请在原位置修复。");
                    status.Text=(known?"更新或修复完成，已保留存档。":"安装完成。")+"打开 "+Path.Combine(path,"DotAbyssLite.exe")+" 即可使用。";
                    MessageBox.Show(this,status.Text,product,MessageBoxButtons.OK,MessageBoxIcon.Information);
                }
            }catch(Exception e){Failed(e);}
            finally{SetBusy(false);}
        }
#endif
        [STAThread]
        public static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if(args.Length==1 && args[0]=="--self-test"){
                using(var f=new Launcher()){
                    f.SetBusy(true);if(f.body.Enabled)return 2;
                    f.SetBusy(false);if(!f.body.Enabled)return 3;
                    PathCheck(@"D:\Games\DotAbyssLite2");
                    try{PathCheck(@"D:\中文\DotAbyssLite2");return 4;}catch(IOException){}
                }
                return 0;
            }
            if(args.Length!=0)return 6;
            bool first;
            using(var mutex=new Mutex(true,@"Local\DotAbyssLite2.Beta1",out first)){
                if(!first){MessageBox.Show("请先退出当前管理器或安装器。",product);return 5;}
                Application.Run(new Launcher());
            }
            return 0;
        }
    }
}
