using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace WatermarkRemover
{
    public class MainForm : Form
    {
        ListView list;
        Button btnAddFiles, btnAddFolder, btnClear, btnClean, btnOutDir;
        CheckBox chkInPlace, chkKeep;
        TextBox txtOutDir;
        Label lblStatus, lblDrop;
        ProgressBar progress;
        BackgroundWorker worker;
        readonly Dictionary<string, FileOutcome> results = new Dictionary<string, FileOutcome>(StringComparer.OrdinalIgnoreCase);

        static readonly Color ColMarked = Color.FromArgb(180, 60, 20);
        static readonly Color ColOk = Color.FromArgb(20, 120, 50);
        static readonly Color ColErr = Color.FromArgb(190, 0, 0);

        public MainForm(string[] initial)
        {
            Text = "Quitar marca de agua IA (C2PA de ChatGPT)";
            Font = new Font("Segoe UI", 9f);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(860, 520);
            MinimumSize = new Size(640, 400);
            StartPosition = FormStartPosition.CenterScreen;
            AllowDrop = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(10) };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(root);

            lblDrop = new Label
            {
                AutoSize = true,
                Text = "Arrastra aquí imágenes o carpetas (PNG, JPEG, WebP). Se elimina el manifiesto C2PA / Content Credentials\n" +
                       "y la metadata de IA sin recomprimir la imagen: los píxeles quedan idénticos.",
                ForeColor = Color.DimGray,
                Margin = new Padding(0, 0, 0, 8)
            };
            root.Controls.Add(lblDrop);

            var top = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0) };
            btnAddFiles = MakeButton("Agregar imágenes...");
            btnAddFolder = MakeButton("Agregar carpeta...");
            btnClear = MakeButton("Vaciar lista");
            btnAddFiles.Click += delegate { AddFilesDialog(); };
            btnAddFolder.Click += delegate { AddFolderDialog(); };
            btnClear.Click += delegate { if (!worker.IsBusy) { list.Items.Clear(); results.Clear(); UpdateStatus(); } };
            top.Controls.AddRange(new Control[] { btnAddFiles, btnAddFolder, btnClear });
            root.Controls.Add(top);

            list = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                HideSelection = false,
                AllowDrop = true
            };
            list.Columns.Add("Archivo", 220);
            list.Columns.Add("Formato", 65);
            list.Columns.Add("Estado", 280);
            list.Columns.Add("Carpeta", 250);
            list.ShowItemToolTips = true;
            list.DoubleClick += delegate { ShowDetails(); };
            list.KeyDown += List_KeyDown;
            var menu = new ContextMenuStrip();
            menu.Items.Add("Ver detalles", null, delegate { ShowDetails(); });
            menu.Items.Add("Abrir carpeta", null, delegate { OpenFolder(); });
            menu.Items.Add("Quitar de la lista", null, delegate { RemoveSelected(); });
            list.ContextMenuStrip = menu;
            root.Controls.Add(list);

            var opts = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 3, Margin = new Padding(0, 8, 0, 0) };
            opts.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            opts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            opts.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            chkInPlace = new CheckBox { AutoSize = true, Text = "Sobrescribir los originales (se guarda una copia .bak)" };
            chkKeep = new CheckBox { AutoSize = true, Text = "Conservar la metadata que no sea de IA (EXIF, comentarios...)" };
            var lblOut = new Label { AutoSize = true, Text = "Carpeta de salida:", Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 3, 3) };
            txtOutDir = new TextBox { Dock = DockStyle.Fill, Margin = new Padding(3, 4, 3, 3) };
            btnOutDir = MakeButton("...");
            btnOutDir.Width = 36;
            btnOutDir.Click += delegate
            {
                using (var d = new FolderBrowserDialog { Description = "Carpeta donde guardar las imágenes limpias" })
                    if (d.ShowDialog(this) == DialogResult.OK) txtOutDir.Text = d.SelectedPath;
            };
            chkInPlace.CheckedChanged += delegate { txtOutDir.Enabled = btnOutDir.Enabled = !chkInPlace.Checked; };
            opts.Controls.Add(chkInPlace, 0, 0); opts.SetColumnSpan(chkInPlace, 3);
            opts.Controls.Add(chkKeep, 0, 1); opts.SetColumnSpan(chkKeep, 3);
            opts.Controls.Add(lblOut, 0, 2);
            opts.Controls.Add(txtOutDir, 1, 2);
            opts.Controls.Add(btnOutDir, 2, 2);
            var hint = new Label { AutoSize = true, ForeColor = Color.Gray, Text = "Si se deja vacía, se guarda junto al original como \"nombre.sin-marca.ext\"." };
            opts.Controls.Add(hint, 1, 3); opts.SetColumnSpan(hint, 2);
            root.Controls.Add(opts);

            var bottom = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 3, Margin = new Padding(0, 8, 0, 0) };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            lblStatus = new Label { AutoSize = true, Anchor = AnchorStyles.Left, Text = "" };
            progress = new ProgressBar { Dock = DockStyle.Fill, Visible = false, Margin = new Padding(3, 8, 8, 3) };
            btnClean = new Button { Text = "Quitar marcas", AutoSize = true, Padding = new Padding(14, 4, 14, 4), Font = new Font(Font, FontStyle.Bold) };
            btnClean.Click += delegate { StartClean(); };
            bottom.Controls.Add(lblStatus, 0, 0);
            bottom.Controls.Add(progress, 1, 0);
            bottom.Controls.Add(btnClean, 2, 0);
            root.Controls.Add(bottom);
            AcceptButton = btnClean;

            worker = new BackgroundWorker { WorkerReportsProgress = true };
            worker.DoWork += Worker_DoWork;
            worker.ProgressChanged += Worker_ProgressChanged;
            worker.RunWorkerCompleted += Worker_Completed;

            DragEnter += OnDragEnter; DragDrop += OnDragDrop;
            list.DragEnter += OnDragEnter; list.DragDrop += OnDragDrop;

            if (initial != null && initial.Length > 0) AddPaths(initial);
            UpdateStatus();
        }

        static Button MakeButton(string text)
        {
            return new Button { Text = text, AutoSize = true, Padding = new Padding(6, 2, 6, 2) };
        }

        // ---------------------------------------------------------------- adding files

        void OnDragEnter(object sender, DragEventArgs e)
        {
            e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) && !worker.IsBusy ? DragDropEffects.Copy : DragDropEffects.None;
        }

        void OnDragDrop(object sender, DragEventArgs e)
        {
            var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (paths != null) AddPaths(paths);
        }

        void AddFilesDialog()
        {
            using (var d = new OpenFileDialog
            {
                Multiselect = true,
                Title = "Elegir imágenes",
                Filter = "Imágenes (*.png;*.jpg;*.jpeg;*.jfif;*.webp)|*.png;*.jpg;*.jpeg;*.jfif;*.webp|Todos los archivos (*.*)|*.*"
            })
                if (d.ShowDialog(this) == DialogResult.OK) AddPaths(d.FileNames);
        }

        void AddFolderDialog()
        {
            using (var d = new FolderBrowserDialog { Description = "Elegir carpeta con imágenes (incluye subcarpetas)" })
                if (d.ShowDialog(this) == DialogResult.OK) AddPaths(new[] { d.SelectedPath });
        }

        void AddPaths(IEnumerable<string> paths)
        {
            if (worker.IsBusy) return;
            Cursor = Cursors.WaitCursor;
            list.BeginUpdate();
            try
            {
                foreach (string f in Processor.Expand(paths))
                {
                    string full = Path.GetFullPath(f);
                    if (results.ContainsKey(full)) continue;
                    FileOutcome o = Processor.Inspect(full);
                    results[full] = o;
                    var item = new ListViewItem(new[] { Path.GetFileName(full), o.Format, o.Message, Path.GetDirectoryName(full) }) { Name = full, UseItemStyleForSubItems = false };
                    item.ToolTipText = full;
                    ColorItem(item, o, false);
                    list.Items.Add(item);
                }
            }
            finally
            {
                list.EndUpdate();
                Cursor = Cursors.Default;
            }
            UpdateStatus();
        }

        static void ColorItem(ListViewItem item, FileOutcome o, bool cleaned)
        {
            Color c;
            if (!o.Ok) c = ColErr;
            else if (cleaned) c = ColOk;
            else c = o.HadMarks ? ColMarked : ColOk;
            item.SubItems[2].ForeColor = c;
        }

        void List_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Delete) RemoveSelected();
            else if (e.KeyCode == Keys.Enter) ShowDetails();
            else if (e.Control && e.KeyCode == Keys.A) foreach (ListViewItem i in list.Items) i.Selected = true;
        }

        void RemoveSelected()
        {
            if (worker.IsBusy) return;
            foreach (ListViewItem i in list.SelectedItems.Cast<ListViewItem>().ToList())
            {
                results.Remove(i.Name);
                list.Items.Remove(i);
            }
            UpdateStatus();
        }

        void OpenFolder()
        {
            if (list.SelectedItems.Count == 0) return;
            FileOutcome o;
            string target = list.SelectedItems[0].Name;
            if (results.TryGetValue(target, out o) && o.OutputPath != null && File.Exists(o.OutputPath)) target = o.OutputPath;
            try { Process.Start("explorer.exe", "/select,\"" + target + "\""); } catch { }
        }

        void ShowDetails()
        {
            if (list.SelectedItems.Count == 0) return;
            FileOutcome o;
            if (!results.TryGetValue(list.SelectedItems[0].Name, out o)) return;
            var sb = new StringBuilder();
            sb.AppendLine(o.Path).AppendLine();
            sb.AppendLine("Estado: " + o.Message);
            if (o.OutputPath != null) sb.AppendLine("Guardado en: " + o.OutputPath);
            sb.AppendLine();
            sb.AppendLine("Marcas encontradas:");
            if (o.Findings.Count == 0) sb.AppendLine("  (ninguna)");
            foreach (string s in o.Findings) sb.AppendLine("  • " + s);
            if (o.Actions.Count > 0)
            {
                sb.AppendLine().AppendLine("Acciones:");
                foreach (string s in o.Actions) sb.AppendLine("  • " + s);
            }
            MessageBox.Show(this, sb.ToString(), "Detalles", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void UpdateStatus()
        {
            int total = results.Count, marked = results.Values.Count(r => r.HadMarks && r.OutputPath == null);
            lblStatus.Text = total == 0 ? "Sin archivos." : total + " archivo(s), " + marked + " con marca de IA pendiente.";
            btnClean.Enabled = total > 0 && !worker.IsBusy;
        }

        // ---------------------------------------------------------------- cleaning

        class Job
        {
            public List<string> Files;
            public bool InPlace, Keep;
            public string OutDir;
        }

        void StartClean()
        {
            if (worker.IsBusy || list.Items.Count == 0) return;
            var files = list.Items.Cast<ListViewItem>().Select(i => i.Name).ToList();
            if (chkInPlace.Checked &&
                MessageBox.Show(this, "Se sobrescribirán " + files.Count + " archivo(s). Se guarda una copia .bak de cada uno.\n¿Continuar?",
                    "Confirmar", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                return;
            SetBusy(true);
            progress.Maximum = files.Count;
            progress.Value = 0;
            worker.RunWorkerAsync(new Job { Files = files, InPlace = chkInPlace.Checked, Keep = chkKeep.Checked, OutDir = txtOutDir.Text.Trim() });
        }

        void Worker_DoWork(object sender, DoWorkEventArgs e)
        {
            var job = (Job)e.Argument;
            int n = 0;
            foreach (string f in job.Files)
            {
                FileOutcome o = Processor.Clean(f, job.InPlace, job.Keep, job.OutDir);
                worker.ReportProgress(++n, o);
            }
        }

        void Worker_ProgressChanged(object sender, ProgressChangedEventArgs e)
        {
            var o = (FileOutcome)e.UserState;
            progress.Value = Math.Min(e.ProgressPercentage, progress.Maximum);
            results[o.Path] = o;
            ListViewItem[] items = list.Items.Find(o.Path, false);
            if (items.Length > 0)
            {
                items[0].SubItems[1].Text = o.Format;
                items[0].SubItems[2].Text = o.Message;
                ColorItem(items[0], o, true);
            }
            lblStatus.Text = "Procesando " + e.ProgressPercentage + " de " + progress.Maximum + "...";
        }

        void Worker_Completed(object sender, RunWorkerCompletedEventArgs e)
        {
            SetBusy(false);
            if (e.Error != null) MessageBox.Show(this, e.Error.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            int ok = results.Values.Count(r => r.OutputPath != null && r.Ok);
            int removed = results.Values.Count(r => r.OutputPath != null && r.Ok && r.HadMarks);
            int fail = results.Values.Count(r => !r.Ok);
            lblStatus.Text = "Listo: " + ok + " procesada(s), " + removed + " con marca eliminada" + (fail > 0 ? ", " + fail + " con error." : ".");
        }

        void SetBusy(bool busy)
        {
            progress.Visible = busy;
            btnClean.Enabled = btnAddFiles.Enabled = btnAddFolder.Enabled = btnClear.Enabled = !busy;
            chkInPlace.Enabled = chkKeep.Enabled = !busy;
            txtOutDir.Enabled = btnOutDir.Enabled = !busy && !chkInPlace.Checked;
            UseWaitCursor = busy;
        }
    }
}
