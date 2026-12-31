using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;

namespace Yuanjian
{
    // Measure with the actual font, monitor DPI and column width. The fourth
    // line is enough to decide whether a collapsed row needs an expand button.
    internal sealed class EntryPreview : Decorator
    {
        const double Line=28, Limit=3*Line+1;
        readonly string value;
        readonly int match, length;
        readonly TextBlock body = new TextBlock {
            FontSize=16, Foreground=Ui.Ink, TextWrapping=TextWrapping.Wrap,
            LineHeight=Line, LineStackingStrategy=LineStackingStrategy.BlockLineHeight
        };
        public readonly Button Toggle=new Button {
            Style=Ui.Style("LinkButton"), HorizontalAlignment=HorizontalAlignment.Left,
            Margin=new Thickness(66,0,0,6), Padding=new Thickness(5,2,5,2), FontSize=13
        };
        public bool Expanded { get; private set; }
        public string Accessible { get; private set; }
        int start;
        double lastWidth;

        public EntryPreview(string value,string query,bool expanded)
        {
            Child=body;Ui.Polish(Toggle);
            this.value=value;
            length=query.Length;
            match=length==0?-1:value.IndexOf(query,StringComparison.OrdinalIgnoreCase);
            AutomationProperties.SetAutomationId(body,"entryPreview");
            AutomationProperties.SetAutomationId(Toggle,"togglePreview");
            SetExpanded(expanded);
            // Accessibility must include the match even when it is far into the body.
            int offset=Math.Max(0,match-15);
            if(offset>0 && char.IsLowSurrogate(value[offset]))--offset;
            Accessible=offset==0?value:"…"+value.Substring(offset);
        }

        public void SetExpanded(bool expanded)
        {
            Expanded=expanded;
            Toggle.Content=expanded?"收起":"展开全文";
            AutomationProperties.SetName(Toggle,(string)Toggle.Content);
            body.TextTrimming=expanded?TextTrimming.None:TextTrimming.CharacterEllipsis;
            RenderText(0);
            InvalidateMeasure();
        }

        void RenderText(int offset)
        {
            start=offset;
            if(match<0) {body.Text=value;return;}
            body.Inlines.Clear();
            body.Inlines.Add(new Run((offset==0?"":"…")+value.Substring(offset,match-offset)));
            body.Inlines.Add(new Run(value.Substring(match,length)) {
                Background=Ui.Tint, Foreground=Ui.Green, FontWeight=FontWeights.SemiBold
            });
            body.Inlines.Add(new Run(value.Substring(match+length)));
        }

        protected override Size MeasureOverride(Size constraint)
        {
            if(Expanded) {
                Toggle.Visibility=Visibility.Visible;
                return base.MeasureOverride(constraint);
            }
            if(start>0 && lastWidth!=constraint.Width)RenderText(0);
            lastWidth=constraint.Width;
            Size probe=new Size(constraint.Width,4*Line+1);
            Size measured=base.MeasureOverride(probe);
            if(measured.Height>Limit && start==0 && match>0 && !Double.IsInfinity(constraint.Width)) {
                // A match below the excerpt remains visible. Expanding restores
                // the prefix, all line breaks and the full highlighted passage.
                int capacity=Math.Max(1,(int)(constraint.Width/body.FontSize));
                int offset=0;
                if(match>=capacity*2 || value.Substring(0,match).Replace("\r\n","\n").Split('\r','\n').Length>3) {
                    offset=Math.Max(match-capacity/2,value.LastIndexOfAny(new[]{'\r','\n'},match-1)+1);
                    offset=Math.Max(0,offset);
                    if(char.IsLowSurrogate(value[offset]))--offset;
                }
                if(offset>0) {
                    RenderText(offset);
                    measured=base.MeasureOverride(probe);
                }
            }
            bool overflow=measured.Height>Limit;
            Toggle.Visibility=overflow || start>0?Visibility.Visible:Visibility.Collapsed;
            return overflow?base.MeasureOverride(new Size(constraint.Width,Limit)):measured;
        }
    }
}
