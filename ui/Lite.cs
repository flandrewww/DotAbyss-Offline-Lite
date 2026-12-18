using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Reflection;

[assembly:AssemblyTitle("DotAbyss Lite")]
[assembly:AssemblyVersion("1.0.0.0")]
[assembly:AssemblyProduct("DotAbyss Lite")]

namespace DotAbyssLite {
 public sealed class InstallState {
    public string source {get;set;}
    public int? stories {get;set;}
    public int? covers {get;set;}
    public int? tavern {get;set;}
    public static InstallState Parse(string json){
        var s=new JavaScriptSerializer().Deserialize<InstallState>(json);
        if(s==null||string.IsNullOrWhiteSpace(s.source)||!(s.stories>=0)||!(s.covers>=0)||!(s.tavern>=0))
            throw new InvalidDataException("安装记录不完整，请检查 state.json。");
        return s;
    }
 }
 static class Backend {
    public static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
    public static string P(string name)=>Path.Combine(Root,name);
    public static string Command(string mode,string source=null){
        string cmd="-IBS -u -X utf8 App/lite.py ";
        switch(mode){
            case "launch":case "sync":case "check":return cmd+mode;
            case "install":
                if(string.IsNullOrWhiteSpace(source)||source.IndexOfAny(new char[]{'"','\r','\n','\0'})>=0||!(source.StartsWith(@"\\") || (source.Length>=3 && char.IsLetter(source[0]) && source[1]==':' && (source[2]=='\\'||source[2]=='/'))))throw new ArgumentException("请选择完整的 DMM 游戏目录。");
                string dir=Path.GetFullPath(source).TrimEnd('\\','/');
                if(dir.Length<3||dir.EndsWith(":"))throw new ArgumentException("请选游戏文件夹，不要选磁盘根目录。");
                return cmd+mode+" \""+dir+"\"";
            default:throw new ArgumentException("无法识别操作。");
        }
    }
    public static ProcessStartInfo StartInfo(string mode,string source=null){
        var start=new ProcessStartInfo(P(@"Runtime\python.exe"),Command(mode,source)){
            WorkingDirectory=Root,CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,
            RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
        return start;
    }
    public static int Run(ProcessStartInfo psi,Action<string> write){
        if(!File.Exists(psi.FileName)||!File.Exists(P(@"App\lite.py")))throw new FileNotFoundException("缺少 Runtime 或 App 文件，请先完整解压 Lite 包。不要单独移动 EXE。");
        using(var p=new Process{StartInfo=psi}){
            p.OutputDataReceived+=(o,e)=>{if(e.Data!=null)write(e.Data);};
            p.ErrorDataReceived+=(o,e)=>{if(e.Data!=null)write(e.Data);};
            p.Start();p.StandardInput.Close();p.BeginOutputReadLine();p.BeginErrorReadLine();p.WaitForExit();return p.ExitCode;
        }
    }
 }
 sealed class Skyline:Panel {
    public Skyline(){DoubleBuffered=true;}
    protected override void OnPaintBackground(PaintEventArgs e){
        if(Width<1||Height<1)return;
        var g=e.Graphics;
        using(var grad=new LinearGradientBrush(ClientRectangle,Color.FromArgb(25,43,67),Color.FromArgb(36,75,87),0f))g.FillRectangle(grad,ClientRectangle);
        float u=Height/112f;
        using(var star=new SolidBrush(Color.FromArgb(145,191,200)))for(int i=0;i<23;i++)g.FillRectangle(star,Width-(24+i*47%300)*u,(10+i*23%68)*u,2*u,2*u);
        using(var moon=new SolidBrush(Color.FromArgb(251,191,104)))for(int i=-8;i<=8;i++){
            int dx=(int)Math.Round(Math.Sqrt(70-i*i));g.FillRectangle(moon,Width-(99+2*dx)*u,(39+i*2)*u,4*dx*u,2*u+1);
        }
        for(int layer=0;layer<3;layer++)using(var b=new SolidBrush(new[]{Color.FromArgb(38,92,106),Color.FromArgb(24,64,83),Color.FromArgb(16,38,58)}[layer])){
            for(int i=0;i<43;i++){
                int h=3+(int)(Math.Abs(Math.Sin(i*.137+layer*2))*(14-layer*3));
                h=Math.Min(h,43-i);g.FillRectangle(b,Width-(i+1)*8*u,Height-h*4*u,8*u+1,h*4*u);
            }
        }
        using(var brush=new SolidBrush(Color.FromArgb(125,235,203))) {
            string[] logo={"1111100","1100110","0000011","1110011","0000011","1100110","1111100"};
            for(int i=0;i<7;i++)for(int j=0;j<7;j++)if(logo[i][j]=='1')g.FillRectangle(brush,(22+j*6)*u,(34+i*6)*u,6*u+.5f,6*u+.5f);
        }
        using(var title=new Font("Segoe UI",20,FontStyle.Bold))using(var sub=new Font("Microsoft YaHei UI",9)){
            g.DrawString("DotAbyss   /   Lite",title,Brushes.White,82*u,21*u);
            using(var b=new SolidBrush(Color.FromArgb(186,212,224)))g.DrawString("离线剧情浏览器    ·    单客户端版",sub,b,85*u,66*u);
        }
    }
 }
 sealed class LiteForm:Form {
    static readonly Color Bg=Color.FromArgb(15,23,36), Surface=Color.FromArgb(25,37,55), Blue=Color.FromArgb(42,62,87), Ink=Color.FromArgb(239,246,255), Sub=Color.FromArgb(168,188,208), Green=Color.FromArgb(112,226,192), Gold=Color.FromArgb(255,192,122);
    static Font Type(float size,bool strong=false)=>new Font("Microsoft YaHei UI",size,strong?FontStyle.Bold:FontStyle.Regular);
    static Label LabelOf(string text,float size,Color fg,bool bold=false)=>new Label{Text=text,Font=Type(size,bold),ForeColor=fg,AutoEllipsis=true,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,Margin=new Padding(4,0,4,0)};
    static Button Btn(string text,bool accent=false){var b=new Button{Text=text,ForeColor=accent?Bg:Ink,BackColor=accent?Green:Blue,FlatStyle=FlatStyle.Flat,Dock=DockStyle.Fill,Font=Type(accent?11:10,true),Margin=new Padding(4,5,4,5),Cursor=Cursors.Hand,UseVisualStyleBackColor=false};b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=accent?Color.FromArgb(145,245,213):Color.FromArgb(57,81,111);return b;}
    static TableLayoutPanel LayoutOf(int columns,params int[] heights){var p=new TableLayoutPanel{RowCount=heights.Length,ColumnCount=columns,Dock=DockStyle.Fill,Margin=Padding.Empty};for(int i=0;i<columns;i++)p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/columns));foreach(int h in heights)p.RowStyles.Add(h==0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,h));return p;}
    readonly Label state=LabelOf("准备就绪",10,Green,true), heading=LabelOf("",14,Ink,true), foot=LabelOf("",9,Sub), path=LabelOf("",9,Sub);
    readonly TextBox source=new TextBox{ReadOnly=true,BackColor=Surface,ForeColor=Ink,BorderStyle=BorderStyle.FixedSingle,Font=Type(10),Dock=DockStyle.Fill,Margin=new Padding(4,11,4,0),TabStop=false};
    readonly TextBox output=new TextBox{ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,BackColor=Color.FromArgb(10,17,27),ForeColor=Sub,BorderStyle=BorderStyle.None,Dock=DockStyle.Fill,Font=Type(9),Margin=new Padding(4)};
    readonly Button install=Btn("创建离线客户端",true),choose=Btn("选择目录"),launch=Btn("▶   启动游戏",true),sync=Btn("同步最新资源"),check=Btn("检查完整性"),refresh=Btn("刷新状态");
    readonly Label[] counts=new Label[3];readonly Panel panel=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty};
    readonly ProgressBar progress=new ProgressBar{Dock=DockStyle.Fill,Margin=new Padding(4,3,4,3),MarqueeAnimationSpeed=0};
    readonly TableLayoutPanel wizard,installed;bool running,bad;InstallState data;
    public LiteForm(){
        Text="DotAbyss Lite  ·  离线剧情浏览器";Font=Type(10);AutoScaleDimensions=new SizeF(96f,96f);AutoScaleMode=AutoScaleMode.Dpi;
        StartPosition=FormStartPosition.CenterScreen;ClientSize=new Size(788,612);MinimumSize=new Size(716,584);BackColor=Bg;ForeColor=Ink;Padding=new Padding(21,17,21,12);
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        var root=LayoutOf(1,104,55,208,39,12,0,32);Controls.Add(root);root.Controls.Add(new Skyline{Dock=DockStyle.Fill,Margin=new Padding(4,0,4,0)});
        var header=LayoutOf(5,0);header.Controls.Add(heading);header.SetColumnSpan(heading,4);header.Controls.Add(refresh);refresh.Margin=new Padding(4,11,4,10);root.Controls.Add(header);root.Controls.Add(panel);
        wizard=LayoutOf(1,31,48,35,35,59);wizard.Controls.Add(LabelOf("选择已下载完整资源的 DMM 游戏目录（包含 ドットアビスX.exe）",10,Ink));
        var picker=LayoutOf(5,0);picker.Controls.Add(source);picker.SetColumnSpan(source,4);picker.Controls.Add(choose);wizard.Controls.Add(picker);
        wizard.Controls.Add(LabelOf("首次安装需联网获取组件。完整复制至少需要 12 GB 空间，不会修改 DMM 原目录。",9.5f,Gold));
        wizard.Controls.Add(LabelOf("请先退出游戏。离线客户端将安装到管理器同目录下的 Client 文件夹。",9.5f,Sub));wizard.Controls.Add(install);
        installed=LayoutOf(1,88,46,64);var stats=LayoutOf(3,0);string[] names={"剧情脚本","预览图片","酒馆剧情组"};
        for(int i=0;i<3;i++){var card=LayoutOf(1,29,0);card.Margin=new Padding(4);card.Padding=new Padding(10,4,6,3);card.BackColor=Surface;card.Controls.Add(LabelOf(names[i],9,Sub));card.Controls.Add(counts[i]=LabelOf("—",17,i==2?Green:Ink,true));stats.Controls.Add(card);}installed.Controls.Add(stats);installed.Controls.Add(path);
        var buttons=LayoutOf(4,0);buttons.Controls.Add(launch);buttons.SetColumnSpan(launch,2);buttons.Controls.Add(sync);buttons.Controls.Add(check);installed.Controls.Add(buttons);
        var line=LayoutOf(4,0);line.Controls.Add(LabelOf("运行记录",10,Ink,true));state.TextAlign=ContentAlignment.MiddleRight;line.Controls.Add(state);line.SetColumnSpan(state,3);root.Controls.Add(line);root.Controls.Add(progress);root.Controls.Add(output);root.Controls.Add(foot);
        choose.Click+=(s,e)=>Browse();install.Click+=async(s,e)=>await Execute("install");launch.Click+=async(s,e)=>await Execute("launch");sync.Click+=async(s,e)=>await Execute("sync");check.Click+=async(s,e)=>await Execute("check");refresh.Click+=(s,e)=>Reload();
        Shown+=(s,e)=>{Reload();Log(data==null?"请将整个 Lite 包解压到可写位置，再选择 DMM 游戏目录。":"离线版已安装。下载新资源并退出官方客户端后，可在此同步。");};
        FormClosing+=(s,e)=>{if(running){e.Cancel=true;MessageBox.Show(this,"请先退出游戏或等待当前任务完成，以免中断文件写入。",Text);}};
    }
    void Log(string text){if(string.IsNullOrWhiteSpace(text))return;if(output.TextLength>85000)output.Text=output.Text.Substring(output.TextLength-52000);output.AppendText(DateTime.Now.ToString("HH:mm:ss  ")+text+Environment.NewLine);}
    void Status(string msg,bool error=false){state.Text=msg;state.ForeColor=error?Gold:Green;}
    void Enable(){install.Enabled=!bad&&!running&&data==null&&Directory.Exists(source.Text);choose.Enabled=!bad&&!running;launch.Enabled=sync.Enabled=check.Enabled=!running&&data!=null;refresh.Enabled=!running;}
    void Reload(){
        bad=false;data=null;var file=Backend.P("state.json");
        try{if(File.Exists(file))data=InstallState.Parse(File.ReadAllText(file,Encoding.UTF8));}
        catch(Exception e){bad=true;Status("安装记录异常",true);Log(e.Message);}
        panel.Controls.Clear();panel.Controls.Add(data==null?wizard:installed);
        heading.Text=bad?"无法读取安装记录":data==null?"首次安装   /   选择资源来源":"我的离线版";
        if(data!=null){counts[0].Text=data.stories.Value.ToString("N0");counts[1].Text=data.covers.Value.ToString("N0");counts[2].Text=data.tavern.Value.ToString("N0");path.Text="资源来源    "+data.source;}
        try{foot.Text="安装位置    "+Backend.P("Client")+"    ·    可用空间 "+(new DriveInfo(Path.GetPathRoot(Backend.Root)).AvailableFreeSpace/1073741824.0).ToString("F1")+" GB";}catch{foot.Text=Backend.P("Client");}
        Enable();
    }
    void Browse(){using(var d=new FolderBrowserDialog{Description="请选择 DMM 游戏安装目录",ShowNewFolderButton=false,SelectedPath=source.Text}){if(d.ShowDialog(this)!=DialogResult.OK)return;source.Text=d.SelectedPath;Enable();}}
    async Task Execute(string mode){
        if(running)return;var labels=mode=="launch"?"运行游戏":mode=="install"?"安装离线版":mode=="sync"?"同步资源":"检查完整性";
        if(mode=="install"||mode=="sync"){
            string prompt=mode=="install"?"联网获取组件，并在以下位置创建独立客户端：\n"+Backend.P("Client")+"\n\n请退出游戏、下载完整资源并预留至少 13 GB。\n安装时从 GitHub、BepInEx 和 NuGet 获取并校验指定组件。\n请阅读 Runtime 下 NOTICE.txt 和 LICENSE.txt（含 Windows 附加条款）。同意这些条件并继续？":"将从已配置的 DMM 目录同步到当前离线版。请先退出游戏，确认继续？";
            if(MessageBox.Show(this,prompt,labels,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        }
        running=true;Enable();progress.Style=ProgressBarStyle.Marquee;progress.MarqueeAnimationSpeed=25;Status(labels+"中…");Log("开始："+labels);
        try{
            var start=Backend.StartInfo(mode,source.Text);
            int code=await Task.Run(()=>Backend.Run(start,msg=>BeginInvoke((Action)(()=>Log(msg)))));
            Reload();if(code!=0)throw new Exception("退出码 "+code+"，请查看上方记录。");if(bad||data==null)throw new Exception("没有找到有效的安装记录。");
            Status(mode=="launch"?"游戏已退出":labels+"完成");Log(state.Text);
        }catch(Exception e){Status(labels+"失败",true);Log("错误："+e.Message);}
        finally{running=false;progress.MarqueeAnimationSpeed=0;progress.Style=ProgressBarStyle.Blocks;Enable();}
    }
 }
 static class Program {
    static void Assert(bool ok){if(!ok)throw new InvalidOperationException("self-test failed");}
    static int Test(){
        var example=Path.Combine(Path.GetPathRoot(Backend.Root),"DMM 游戏 & test","ドットアビスX");
        var install=Backend.StartInfo("install",example+"\\");Assert(install.Arguments=="-IBS -u -X utf8 App/lite.py install \""+example+"\"");
        foreach(var mode in new[]{"launch","sync","check"}){var p=Backend.StartInfo(mode);Assert(p.WorkingDirectory==Backend.Root&&!p.UseShellExecute&&p.FileName==Backend.P(@"Runtime\python.exe")&&p.Arguments=="-IBS -u -X utf8 App/lite.py "+mode);}
        var s=InstallState.Parse("{\"source\":\"测试\",\"stories\":1569,\"covers\":1500,\"tavern\":264}");Assert(s.stories==1569&&s.covers==1500&&s.tavern==264&&s.source=="测试");
        try{InstallState.Parse("{}");return 2;}catch(InvalidDataException){}
        try{Backend.Command("install","relative");return 3;}catch(ArgumentException){}
        try{Backend.Command("other");return 4;}catch(ArgumentException){}
        using(var first=new Mutex(true,"Local\\DotAbyssLite_SelfTest_"+Process.GetCurrentProcess().Id,out var owns))using(var second=new Mutex(true,"Local\\DotAbyssLite_SelfTest_"+Process.GetCurrentProcess().Id,out var other))Assert(owns&&!other);
        return 0;
    }
    [STAThread]public static int Main(string[] args){
        bool test=Array.IndexOf(args,"--self-test")>=0;try{
            if(test)return Test();
            using(var instance=new Mutex(true,"Local\\DotAbyssLite_UI_v1",out var first)){
                if(!first){MessageBox.Show("Lite 管理器已打开，请使用现有窗口。");return 0;}
                Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new LiteForm());return 0;
            }
        }catch(Exception ex){if(!test)MessageBox.Show(ex.Message,"DotAbyss Lite",MessageBoxButtons.OK,MessageBoxIcon.Error);return 1;}
    }
 }
}
