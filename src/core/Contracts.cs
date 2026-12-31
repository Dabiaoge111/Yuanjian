using System;
using System.Collections.Generic;
using System.Windows;

namespace Yuanjian {
 public sealed class Photo {
    public string Id = Guid.NewGuid().ToString("N"), Format, Hash;
    public int Size;
    // Drafts contain original bytes. Entry metadata excludes them. Never persist external paths.
    public byte[] Data;
 }
 public sealed class Entry {
    internal string InitialText; // Only the encrypted backup may carry this alongside current text.
    public bool IsLetter;
    public string Id, RequestId, Text, Source, Written, Precision, Created, Zone, Hash, ParentId;
    public bool Private, Starred;
    public bool NoRandom;
    public List<string> Tags = new List<string>();
    public List<Photo> Photos = new List<Photo>();
    public List<Revision> Revisions = new List<Revision>();
    public Plan Plan;
 }
 public sealed class Revision { public string Id, Text, Created, Range; }
 public sealed class Plan {
    public string Id, Date, Zone, State, LastNotified;
    // State = pending | later | read | cancelled. Date yyyy-MM-dd in Windows Zone.
 }
 public sealed class Draft {
    public string PendingTag;
    public bool IsLetter;
    public List<string> Tags = new List<string>(); // explicitly attached tags
    public List<Photo> Photos = new List<Photo>();
    public string RequestId = Guid.NewGuid().ToString("N");
    public string Text = "", Written, Precision, ParentId, Due, Zone;
    // Written: null for now, or yyyy-MM-dd for backfill (Precision year/month/day).
    // Due yyyy-MM-dd, Zone Windows time zone ID. Keys: capture, reply:<ParentId>, revision:<ParentId>.
 }
 public interface IClock { DateTimeOffset Now { get; } string Zone { get; } }
 public sealed class LocalClock : IClock {
    public DateTimeOffset Now { get { return DateTimeOffset.Now; } }
    public string Zone { get { return TimeZoneInfo.Local.Id; } }
 }
 public interface IJournal : IDisposable {
    Entry Save(Draft draft); // atomically clear corresponding draft, reply marks parent plan read
    Draft LoadDraft(string key); // null when absent
    void PutDraft(string key, Draft draft); // null to discard
    List<Entry> Find(string query, string datePrefix); // empty = all, newest written first
    Entry Get(string id); // null when absent
#if JOURNAL_TEST || REVISIT_TEST || CAPTURE_CHECKS
    void Revise(string id,string text,string range);
#endif
    void EditBody(string id,string expectedHash,string text);
    void SetPrivate(string id, bool value);
    void SetStarred(string id, bool value);
    void SetTags(string id, IEnumerable<string> tags);
    void SetNoRandom(string id, bool value);
    byte[] ReadPhoto(string entryId, string photoId, bool thumbnail);
    void Remove(string id, bool wholeThread);
    void Schedule(string id, string date, string zone, string state);
    void Export(string folder, string[] ids); // empty new folder; null ids = all
    void Backup(string file, string password);
    string Preview(string file, string password); // human-readable summary, read-only
    void Restore(string file, string password); // empty db only
 }
 // C: new JournalStore(string folder, IClock clock) : IJournal.
 // Entry.Source = capture | backfill | reply. Created ISO 8601, Written starts yyyy-MM-dd.
 public interface IHost {
    IJournal Store { get; }
    IClock Clock { get; }
    Window Shell { get; }
    void Capture();
    void Library();
    void Detail(string id);
    void Inbox();
    void Settings();
    void HideToTray();
    void Saved(string id); // capture committed, hide & restore previous foreground
    void Notice(string message);
 }
 public interface ILetterHost {
    void WriteLetter();
    void OpenLetter(string id);
 }
 public static class LetterRules {
    public static bool Sealed(Entry entry) {
        return entry!=null && entry.IsLetter && (entry.Plan==null || entry.Plan.State!="read");
    }
 }
 // B: Desktop receives separate hotkey and full-window callbacks.
 //   : IDisposable; bool Register(string gesture), void Reveal(), void Hide(), void Notify(string text)
 //   static bool Desktop.FirstInstance(Action activate) keeps mutex, dispatch callback to UI thread
 //   new CaptureView(IHost host) : UserControl, new LibraryView(IHost host, string detailId) : UserControl
 //   new JournalBox() : TextBox, event Action Submit; Ctrl+Enter guarded by IME; Escape bubbles except composition
 // D: new InboxView(IHost host) : UserControl, new ThreadView(IHost host, string entryId) : UserControl
 //   static List<Entry> Revisit.Due(IJournal store, IClock clock)
 // B embeds ThreadView below original and revision in details. Root sets app-wide WPF styles.
 public interface IFlush { void Flush(); } // capture, detail, inbox flush any pending draft before leave
}
