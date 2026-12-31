using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Yuanjian {
    // Keep the shell's keyboard navigation, dismissal and accessibility semantics.
    internal sealed class TrayMenu : ContextMenuStrip {
        readonly Font face;
        readonly bool custom;
        public TrayMenu(Action full,Action mini,Action library,Action quit) {
            custom=!SystemInformation.HighContrast;
            if(custom) {
                ShowImageMargin=false;
                ShowCheckMargin=false;
                face=new Font("Microsoft YaHei UI",10f,FontStyle.Regular,GraphicsUnit.Point);
                Font=face;
                Renderer=new IndigoRenderer();
                BackColor=Color.White;
            }
            AddAction("完整随手记","write",full);
            AddAction("迷你随手记","mini",mini);
            AddAction("原笺簿","book",library);
            Items.Add(new ToolStripSeparator());
            AddAction("退出原笺","exit",quit);
            Opening+=delegate {SizeRows();};
            Opened+=delegate {Shape();};
            SizeChanged+=delegate {Shape();};
        }
        static GraphicsPath Rounded(RectangleF rect,float radius) {
            var path=new GraphicsPath();
            float d=radius*2;
            path.AddArc(rect.Left,rect.Top,d,d,180,90);
            path.AddArc(rect.Right-d,rect.Top,d,d,270,90);
            path.AddArc(rect.Right-d,rect.Bottom-d,d,d,0,90);
            path.AddArc(rect.Left,rect.Bottom-d,d,d,90,90);
            path.CloseFigure();return path;
        }
        void Shape() {
            if(!custom || Width<50 || Height<50 || !IsHandleCreated)return;
            using(var path=Rounded(new RectangleF(0,0,Width,Height),11*DeviceDpi/96f))
                Region=new Region(path);
        }
        protected override void OnDpiChangedAfterParent(EventArgs e) {
            base.OnDpiChangedAfterParent(e);SizeRows();Shape();
        }
        void AddAction(string text,string id,Action action) {
            var item=new ToolStripMenuItem(text){Name=id,AccessibleName=text};
            item.Click+=delegate { action(); };
            Items.Add(item);
        }
        internal void SizeRows() {
            if(!custom)return;
            int unit=TextRenderer.MeasureText("笺",Font).Height;
            int width=Math.Max(10*unit,TextRenderer.MeasureText("完整随手记",Font).Width+4*unit);
            SuspendLayout();
            Padding=new Padding(0,unit/3,0,unit/3);
            MinimumSize=new Size(width+Padding.Horizontal,0);
            foreach(ToolStripItem item in Items) {
                item.AutoSize=false;
                item.Margin=Padding.Empty;
                item.Size=new Size(width,item is ToolStripSeparator?unit/2:unit*2);
            }
            ResumeLayout(true);
        }
        protected override void Dispose(bool disposing) {
            base.Dispose(disposing);
            if(disposing && face!=null)face.Dispose();
        }

        sealed class IndigoRenderer : ToolStripRenderer {
            static readonly Color Ink=Color.FromArgb(41,43,65),Line=Color.FromArgb(227,229,240),
                Indigo=Color.FromArgb(80,78,198),Exit=Color.FromArgb(180,62,72);
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) {e.Graphics.Clear(Color.White);}
            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) {
                var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
                float scale=e.ToolStrip.DeviceDpi/96f;
                using(var path=Rounded(new RectangleF(.5f,.5f,e.ToolStrip.Width-1,e.ToolStrip.Height-1),11*scale))
                using(var pen=new Pen(Line))g.DrawPath(pen,path);
            }
            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) {
                int y=e.Item.Height/2;
                using(var pen=new Pen(Line))e.Graphics.DrawLine(pen,e.Item.Height,y,e.Item.Width-e.Item.Height,y);
            }
            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) {
                int h=e.Item.Height,w=e.Item.Width;
                bool exit=e.Item.Name=="exit";
                var g=e.Graphics;
                var state=g.Save();
                g.SmoothingMode=SmoothingMode.AntiAlias;
                if(e.Item.Selected) {
                    float scale=e.ToolStrip.DeviceDpi/96f;
                    using(var path=Rounded(new RectangleF(5*scale,1,w-10*scale,h-2),8*scale))
                    using(var brush=new SolidBrush(exit?Color.FromArgb(255,241,242):Color.FromArgb(241,242,255)))
                        g.FillPath(brush,path);
                }
                g.TranslateTransform(h*.40f,h*.25f);g.ScaleTransform(h/48f,h/48f);
                using(var pen=new Pen(exit?Exit:Indigo,1.7f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}) {
                    switch(e.Item.Name) {
                        case "write":
                            g.DrawLines(pen,new[]{new Point(13,5),new Point(4,5),new Point(4,21),new Point(20,21),new Point(20,12)});
                            g.DrawPolygon(pen,new[]{new Point(9,16),new Point(10,12),new Point(19,3),new Point(22,6),new Point(13,15)});break;
                        case "mini":g.DrawRectangle(pen,3,5,18,14);g.DrawLine(pen,7,10,17,10);g.DrawLine(pen,7,14,12,14);break;
                        case "book":g.DrawRectangle(pen,4,3,16,18);g.DrawLine(pen,8,3,8,21);g.DrawLine(pen,12,8,16,8);break;
                        case "exit":g.DrawArc(pen,4,4,16,16,-55,290);g.DrawLine(pen,12,2,12,11);break;
                    }
                }
                g.Restore(state);
            }
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) {
                int h=e.Item.Height;
                TextRenderer.DrawText(e.Graphics,e.Text,e.TextFont,new Rectangle(h+h/9,0,e.Item.Width-h-h/9,h),
                    e.Item.Name=="exit"?Exit:e.Item.Selected?Indigo:Ink,
                    TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
            }
        }
    }
}
