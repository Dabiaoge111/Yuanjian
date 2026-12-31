using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace Yuanjian
{
    // Shared plain-text input. During IME composition neither Return nor Esc is an app command.
    public sealed class JournalBox : TextBox
    {
        public event Action Submit;
        private bool composing;
        private bool submitting;
        static readonly Regex listItem = new Regex(
            @"\A([ \t]*)(?:([-*])([ \t]+)|([0-9]{1,9})(\.([ \t]+)|、[ \t]*))",
            RegexOptions.CultureInvariant);

        public JournalBox()
        {
            AcceptsReturn = true;
            TextWrapping = TextWrapping.Wrap;
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            SpellCheck.SetIsEnabled(this, false);
            TextCompositionManager.AddPreviewTextInputStartHandler(this, Start);
            TextCompositionManager.AddPreviewTextInputUpdateHandler(this, Start);
            TextCompositionManager.AddPreviewTextInputHandler(this, Finish);
            LostKeyboardFocus += delegate { composing = false; };
        }

        private void Start(object sender, TextCompositionEventArgs e)
        {
            composing = true;
        }

        private void Finish(object sender, TextCompositionEventArgs e) { composing = false; }

        [DllImport("imm32.dll")] private static extern IntPtr ImmGetContext(IntPtr hwnd);
        [DllImport("imm32.dll")] private static extern bool ImmReleaseContext(IntPtr hwnd, IntPtr imc);
        [DllImport("imm32.dll")] private static extern int ImmGetCompositionStringW(IntPtr imc, uint index, IntPtr buffer, uint size);

        internal bool IsComposing()
        {
            if (composing) return true;
            var source = PresentationSource.FromVisual(this) as HwndSource;
            if (source == null) return false;
            var context = ImmGetContext(source.Handle);
            if (context == IntPtr.Zero) return false;
            try { return ImmGetCompositionStringW(context, 8, IntPtr.Zero, 0) > 0; }
            finally { ImmReleaseContext(source.Handle, context); }
        }

        // Work from physical line breaks. Visual wraps and the TextBox line index
        // must never turn a dash in the middle of a sentence into a list item.
        internal bool ContinueList(bool softBreak)
        {
            if (!AcceptsReturn || IsReadOnly || SelectionLength!=0 || IsComposing()) return false;
            int cursor=CaretIndex;
            string value=Text;
            int start=cursor, end=cursor;
            while(start>0 && value[start-1]!='\n' && value[start-1]!='\r')start--;
            while(end<value.Length && value[end]!='\n' && value[end]!='\r')end++;
            string line=value.Substring(start,end-start);
            var match=listItem.Match(line);
            if(!match.Success || cursor<start+match.Length)return false;
            string insert="\r\n";
            int remove=0;
            if(!softBreak) {
                if(String.IsNullOrWhiteSpace(line.Substring(match.Length))) {
                    cursor=start;
                    remove=line.Length;
                    insert="";
                } else if(match.Groups[4].Success) {
                    string number=match.Groups[4].Value;
                    int next=Int32.Parse(number,CultureInfo.InvariantCulture)+1;
                    insert+=match.Groups[1].Value+next.ToString("D"+number.Length,CultureInfo.InvariantCulture)+match.Groups[5].Value;
                } else insert+=match.Value;
            }
            // Keep each Enter as a single undoable plain-text edit.
            using(DeclareChangeBlock()) {
                Select(cursor,remove);
                SelectedText=insert;
                Select(cursor+insert.Length,0);
            }
            return true;
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.ImeProcessed) return;
            if (e.Key == Key.Escape && IsComposing())
            {
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Return && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
                if (e.IsRepeat || submitting || IsComposing() || Submit == null) return;
                submitting = true;
                try { Submit(); }
                finally { submitting = false; }
                return;
            }
            if (e.Key == Key.Return && (Keyboard.Modifiers == ModifierKeys.None || Keyboard.Modifiers == ModifierKeys.Shift)
                && ContinueList(Keyboard.Modifiers == ModifierKeys.Shift))
            {
                e.Handled = true;
                return;
            }
            base.OnPreviewKeyDown(e);
        }
    }
}
