using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Serialization;

namespace Nootes
{
    internal class AppContext : ApplicationContext
    {
        public readonly NootesStore Store;
        public string DataPath;
        public readonly float Scale;

        private readonly Dictionary<string, MainForm> windows = new Dictionary<string, MainForm>();
        private bool exiting;
        private bool saveErrorShown;

        public AppContext()
        {
            Scale = Ui.Scale();
            DataPath = AppPaths.Resolve();
            Store = LoadStore(DataPath);
            Normalize();
            OpenInitial();
        }

        public IEnumerable<MainForm> Windows
        {
            get { return windows.Values; }
        }

        public MainForm FormFor(string sectionId)
        {
            MainForm f;
            if (sectionId != null && windows.TryGetValue(sectionId, out f)) return f;
            return null;
        }

        // ---------- loading / saving ----------

        private static NootesStore NewStore()
        {
            return new NootesStore();
        }

        private static NootesStore LoadStore(string path)
        {
            if (!File.Exists(path)) return NewStore();

            try
            {
                XDocument doc = XDocument.Load(path);
                if (doc.Root == null) throw new XmlException("empty document");

                bool v2 = doc.Root.Element("Sections") != null;
                using (XmlReader reader = doc.CreateReader())
                {
                    if (v2)
                    {
                        XmlSerializer ser = new XmlSerializer(typeof(NootesStore));
                        NootesStore store = (NootesStore)ser.Deserialize(reader);
                        return store ?? NewStore();
                    }

                    XmlSerializer legacySer = new XmlSerializer(typeof(LegacyStore));
                    LegacyStore legacy = (LegacyStore)legacySer.Deserialize(reader);
                    TryCopy(path, path + ".v1.bak", false);
                    return Migrate(legacy);
                }
            }
            catch (Exception)
            {
                TryCopy(path, path + ".broken", true);
                return NewStore();
            }
        }

        private static NootesStore Migrate(LegacyStore legacy)
        {
            NootesStore store = new NootesStore();
            Section section = new Section();
            section.Id = Guid.NewGuid().ToString("N");
            section.Name = "便签";
            section.ColorIndex = 0;
            section.X = legacy != null ? legacy.X : 0;
            section.Y = legacy != null ? legacy.Y : 0;
            section.Width = legacy != null ? legacy.Width : 0;
            section.Height = legacy != null ? legacy.Height : 0;
            section.TopMost = legacy == null || legacy.TopMost;
            section.Compact = legacy != null && legacy.Compact;
            section.Open = true;
            section.Notes = legacy != null && legacy.Notes != null ? legacy.Notes : new List<Note>();
            store.Sections.Add(section);
            store.LastActive = section.Id;
            return store;
        }

        private void Normalize()
        {
            if (Store.Sections == null) Store.Sections = new List<Section>();
            Store.Sections.RemoveAll(delegate (Section s) { return s == null; });

            HashSet<string> ids = new HashSet<string>();
            foreach (Section section in Store.Sections)
            {
                if (string.IsNullOrEmpty(section.Id) || ids.Contains(section.Id))
                {
                    section.Id = Guid.NewGuid().ToString("N");
                }
                ids.Add(section.Id);

                if (string.IsNullOrEmpty(section.Name)) section.Name = "便签";
                if (section.ColorIndex < 0 || section.ColorIndex >= Palette.SectionColors.Length)
                {
                    section.ColorIndex = 0;
                }
                if (section.Notes == null) section.Notes = new List<Note>();
                section.Notes.RemoveAll(delegate (Note n) { return n == null; });
                foreach (Note note in section.Notes)
                {
                    if (string.IsNullOrEmpty(note.Id)) note.Id = Guid.NewGuid().ToString("N");
                    if (note.Text == null) note.Text = "";
                    if (string.IsNullOrEmpty(note.Created)) note.Created = Fmt.Iso(DateTime.Now);
                }
                if (section.Width < 0) section.Width = 0;
                if (section.Height < 0) section.Height = 0;
            }

            if (Store.Sections.Count == 0)
            {
                Section section = CreateDefaultSection();
                Store.Sections.Add(section);
            }

            if (string.IsNullOrEmpty(Store.LastActive) ||
                !Store.Sections.Any(delegate (Section s) { return s.Id == Store.LastActive; }))
            {
                Store.LastActive = Store.Sections[0].Id;
            }
        }

        private Section CreateDefaultSection()
        {
            Section section = new Section();
            section.Id = Guid.NewGuid().ToString("N");
            section.Name = "便签";
            section.ColorIndex = 0;
            section.TopMost = true;
            section.Open = true;
            return section;
        }

        private void OpenInitial()
        {
            List<Section> toOpen = Store.Sections.Where(delegate (Section s) { return s.Open; }).ToList();
            if (toOpen.Count == 0)
            {
                Section pick = Store.Sections.FirstOrDefault(delegate (Section s) { return s.Id == Store.LastActive; });
                if (pick == null) pick = Store.Sections[0];
                pick.Open = true;
                toOpen.Add(pick);
            }

            foreach (Section section in toOpen)
            {
                OpenSection(section, false, false);
            }

            if (windows.Count > 0) Save();
        }

        public void Save()
        {
            if (Store == null) return;

            foreach (MainForm form in new List<MainForm>(windows.Values))
            {
                if (form != null && !form.IsDisposed) form.CaptureState();
            }

            try
            {
                WriteStore(DataPath);
            }
            catch
            {
                string fallback = AppPaths.Fallback();
                if (!string.Equals(DataPath, fallback, StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        DataPath = fallback;
                        WriteStore(DataPath);
                        return;
                    }
                    catch
                    {
                    }
                }

                if (!saveErrorShown)
                {
                    saveErrorShown = true;
                    MainForm owner = Form.ActiveForm as MainForm;
                    string message = "无法保存便签数据：\n" + DataPath +
                                     "\n\n请检查文件是否被占用，或目录是否可写。";
                    if (owner != null)
                    {
                        MessageBox.Show(owner, message, "Nootes", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    else
                    {
                        MessageBox.Show(message, "Nootes", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            }
        }

        private void WriteStore(string path)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

            string tmp = path + ".tmp";
            XmlSerializer ser = new XmlSerializer(typeof(NootesStore));
            using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                ser.Serialize(fs, Store);
            }

            if (File.Exists(path))
            {
                File.Replace(tmp, path, null);
            }
            else
            {
                File.Move(tmp, path);
            }
        }

        private static void TryCopy(string from, string to, bool overwrite)
        {
            try
            {
                if (!File.Exists(from)) return;
                if (!overwrite && File.Exists(to)) return;
                File.Copy(from, to, true);
            }
            catch
            {
            }
        }

        // ---------- windows / sections ----------

        public MainForm OpenSection(Section section, bool beginRename, bool persist)
        {
            if (section == null) return null;

            MainForm existing;
            if (windows.TryGetValue(section.Id, out existing) && existing != null && !existing.IsDisposed)
            {
                existing.ActivateWindow();
                if (beginRename) existing.BeginTitleEdit();
                return existing;
            }

            section.Open = true;
            MainForm form = new MainForm(this, section);
            windows[section.Id] = form;
            form.FormClosed += OnFormClosed;
            form.Show();
            form.BringToFront();
            form.Activate();
            Store.LastActive = section.Id;
            if (persist) Save();
            if (beginRename)
            {
                form.BeginInvoke(new Action(delegate
                {
                    if (form.IsDisposed) return;
                    form.Activate();
                    form.BeginTitleEdit();
                }));
            }
            return form;
        }

        public MainForm NewSection(MainForm from)
        {
            Section section = new Section();
            section.Id = Guid.NewGuid().ToString("N");
            section.Name = NextSectionName();
            section.ColorIndex = NextColorIndex();
            section.TopMost = true;
            section.Open = true;
            Store.Sections.Add(section);

            MainForm form = OpenSection(section, false, true);
            return form;
        }

        private string NextSectionName()
        {
            int number = Store.Sections.Count + 1;
            while (Store.Sections.Any(delegate (Section s) { return s.Name == "分区 " + number; }))
            {
                number++;
            }
            return "分区 " + number;
        }

        private int NextColorIndex()
        {
            for (int i = 0; i < Palette.SectionColors.Length; i++)
            {
                int index = i;
                if (!Store.Sections.Any(delegate (Section s) { return s.ColorIndex == index; })) return index;
            }
            return Store.Sections.Count % Palette.SectionColors.Length;
        }

        public void SetActive(MainForm form)
        {
            if (form == null || form.Section == null) return;
            Store.LastActive = form.Section.Id;
        }

        private void OnFormClosed(object sender, FormClosedEventArgs e)
        {
            MainForm form = sender as MainForm;
            if (form == null) return;

            windows.Remove(form.Section.Id);

            if (exiting)
            {
                return;
            }

            form.Section.Open = false;

            if (windows.Count == 0)
            {
                Save();
                ExitThread();
                return;
            }

            if (Store.LastActive == form.Section.Id)
            {
                Store.LastActive = windows.Values.First().Section.Id;
            }
            Save();
        }

        public void ExitAll()
        {
            if (exiting) return;
            exiting = true;
            Save();

            foreach (MainForm form in new List<MainForm>(windows.Values))
            {
                if (form != null && !form.IsDisposed) form.Close();
            }

            Save();
            ExitThread();
        }

        public void RefreshSection(string sectionId)
        {
            MainForm form = FormFor(sectionId);
            if (form != null) form.RefreshNotes();
        }

        // ---------- placement ----------

        public Rectangle SuggestBounds(MainForm self)
        {
            float scale = Scale;
            int pad = (int)Math.Round(16 * scale);
            int offset = (int)Math.Round(36 * scale);
            int width = (int)Math.Round(352 * scale);
            int height = (int)Math.Round(560 * scale);

            MainForm active = FormFor(Store.LastActive);
            if (active == self) active = null;
            if (active == null) active = Form.ActiveForm as MainForm;
            if (active == self) active = null;
            if (active != null && active.WindowState == FormWindowState.Minimized) active = null;
            Rectangle wa = active != null ? Screen.FromControl(active).WorkingArea : Screen.PrimaryScreen.WorkingArea;

            width = Math.Min(width, wa.Width - pad * 2);
            height = Math.Min(height, wa.Height - pad * 2);
            int maxX = wa.Right - width - pad;
            int maxY = wa.Bottom - height - pad;

            int x;
            int y;
            if (active != null)
            {
                x = active.Left + offset;
                y = active.Top + offset;
                if (x > maxX) x = active.Left - width - offset;
                if (y > maxY) y = active.Top - height - offset;
                if (x < wa.Left + pad) x = wa.Left + pad;
                if (y < wa.Top + pad) y = wa.Top + pad;
            }
            else
            {
                x = maxX;
                y = wa.Top + (int)Math.Round(64 * scale);
            }

            x = Math.Max(wa.Left + pad, Math.Min(x, maxX));
            y = Math.Max(wa.Top + pad, Math.Min(y, maxY));
            return new Rectangle(x, y, width, height);
        }

        public Rectangle ClampBounds(Rectangle bounds)
        {
            Rectangle wa = Screen.FromRectangle(bounds).WorkingArea;
            int pad = (int)Math.Round(16 * Scale);
            bounds.Width = Math.Min(bounds.Width, wa.Width - pad * 2);
            bounds.Height = Math.Min(bounds.Height, wa.Height - pad * 2);
            bounds.X = Math.Max(wa.Left + pad, Math.Min(bounds.X, wa.Right - bounds.Width - pad));
            bounds.Y = Math.Max(wa.Top + pad, Math.Min(bounds.Y, wa.Bottom - bounds.Height - pad));
            return bounds;
        }
    }
}
