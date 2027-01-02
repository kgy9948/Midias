using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace Midias
{
    internal sealed class SongSearch : Form
    {
        readonly TextBox title = new TextBox(), artist = new TextBox();
        readonly ListView results = new ListView();
        readonly Label status = new Label();
        readonly Button apply = new Button(), search = new Button();
        readonly CheckBox[] sources;
        CancellationTokenSource active;
        public Lyrics.Version Pick;
        Lyrics.Version Selected => results.SelectedItems.Count == 1 ? results.SelectedItems[0].Tag as Lyrics.Version : null;
        static string Tr(string s) => I18n.T(s);
        public SongSearch(Track song)
        {
            var t = T.Cur;
            Text = Tr("곡 수동 검색") + "  ·  " + Ui.Time(song.Dur);
            Font = t.Font; BackColor = t.Window; ForeColor = t.Text;
            StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
            ClientSize = new Size(T.Dpi(760),T.Dpi(490)); MinimumSize = new Size(T.Dpi(570),T.Dpi(420));
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(T.Dpi(14)), ColumnCount = 3, RowCount = 7 };
            Controls.Add(layout);
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,57));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,43));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,T.Dpi(144)));
            foreach (int h in new[]{26,38,35,32,0,34,44})
                layout.RowStyles.Add(h==0 ? new RowStyle(SizeType.Percent,100) : new RowStyle(SizeType.Absolute,T.Dpi(h)));
            void Row(Control c,int y,int span=3) { layout.Controls.Add(c,0,y); layout.SetColumnSpan(c,span); c.Dock=DockStyle.Fill; }
            Label L(string s) => new Label { Text=Tr(s), Dock=DockStyle.Fill, TextAlign=ContentAlignment.MiddleLeft, ForeColor=t.SubText };
            var q = Lyrics.QueryTrack(song);
            title.Text=q.Title; artist.Text=Lyrics.MissingArtist(q.Artist) ? "" : Lyrics.ArtistQuery(q);
            layout.Controls.Add(L("곡명"),0,0); layout.Controls.Add(L("가수 (선택)"),1,0);
            foreach (var box in new[]{title,artist})
            {
                box.BackColor=t.Surface; box.ForeColor=t.Text; box.MaxLength=300; box.Dock=DockStyle.Fill;
                layout.Controls.Add(box,box==title?0:1,1);
            }
            foreach (var b in new[]{search,apply})
            {
                b.FlatStyle=FlatStyle.Flat; b.FlatAppearance.BorderSize=0; b.BackColor=t.Accent;
                b.ForeColor=t.Dark?Color.Black:Color.White; b.Dock=DockStyle.Fill;
            }
            search.Text=Tr("검색"); layout.Controls.Add(search,2,1); AcceptButton=search;
            var checks=new FlowLayoutPanel();
            sources=new[]{"LRCLIB","Karalyr","lyrics.ovh"}.Select(s=>new CheckBox{Text=s,Checked=true,AutoSize=true,Margin=new Padding(3,4,16,0)}).ToArray();
            checks.Controls.AddRange(sources); Row(checks,2);
            Row(L("검색을 누르면 입력한 곡명과 가수를 선택한 검색처에 보냅니다."),3);
            results.View=View.Details; results.FullRowSelect=true; results.MultiSelect=false;
            results.HideSelection=false; results.BackColor=t.Surface; results.ForeColor=t.Text;
            results.BorderStyle=BorderStyle.None;
            foreach (string col in new[]{"곡명","가수","검색처","언어","시간","가사"}) results.Columns.Add(Tr(col));
            results.Resize += (s,e) => {
                int w=Math.Max(440,results.ClientSize.Width-T.Dpi(24));
                int i=0; foreach(int n in new[]{26,21,15,13,10,15}) results.Columns[i++].Width=w*n/100;
            };
            Row(results,4); status.TextAlign=ContentAlignment.MiddleLeft; status.AutoEllipsis=true; Row(status,5);
            Row(L("길이가 다르면 자동 넘김 없이 표시합니다."),6,2);
            layout.Controls.Add(apply,2,6); apply.Enabled=false; apply.Text=Tr("선택한 가사 적용");
            results.SelectedIndexChanged += (s,e) => { apply.Enabled=Selected!=null; apply.Text=Tr(Selected?.Text==null?"가사 확인":"선택한 가사 적용"); };
            search.Click += (s,e) => Run();
            results.DoubleClick += (s,e) => Choose();
            apply.Click += (s,e) => Choose();
            FormClosed += (s,e) => active?.Cancel();
            KeyPreview=true; KeyDown += (s,e)=>{if(e.KeyCode==Keys.Escape) Close();};
        }
        void Choose()
        {
            var v=Selected; if(v==null)return;
            if(v.Text==null) { title.Text=v.Title; artist.Text=v.Artist; Run(); return; }
            Pick=v; DialogResult=DialogResult.OK;
        }
        async void Run()
        {
            var query=new Track {Title=title.Text.Trim(),Artist=artist.Text.Trim()};
            var names=sources.Where(c=>c.Checked).Select(c=>c.Text).ToArray();
            if(query.Title=="" || names.Length==0) { status.Text=Tr(query.Title==""?"곡명":"검색처"); return; }
            active?.Cancel();
            using(var token=active=new CancellationTokenSource())
            {
                results.Items.Clear(); apply.Enabled=false; status.Text=Tr("가사를 찾는 중…");
                var stats=new System.Collections.Generic.List<string>();
                async Task Fetch(string name)
                {
                    try
                    {
                        var list=await Lyrics.Manual(query,name,token.Token);
                        if(token.IsCancellationRequested || IsDisposed)return;
                        foreach(var v in list)
                        {
                            var row=new ListViewItem(new[]{v.Title,v.Artist,name,v.Script==null?"—":Tr(v.Script),v.Dur>0?Ui.Time(v.Dur):"—",
                                Tr(v.Text==null?"곡 정보만":v.Synced?"시각 있음":"시각 없음")}){Tag=v};
                            results.Items.Add(row);
                        }
                        stats.Add(name+" "+list.Count);
                    }
                    catch(Exception){ if(token.IsCancellationRequested || IsDisposed)return; stats.Add(name+" "+Tr("응답 실패")); }
                    status.Text=string.Join("    ·    ",stats);
                }
                await Task.WhenAll(names.Select(Fetch));
                if(active!=token || IsDisposed)return;
                active=null;
                if(results.Items.Count==0)status.Text+="    "+Tr("곡명만으로 다시 검색해 보세요.");
            }
        }
    }
}
