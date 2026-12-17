using System;
using System.Collections.Generic;
using System.Data;
using System.Data.OleDb;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ERP
{
    // ROLL-MATERIAL — boxes on the MRN, only when the godown is Roll Material Godown.
    // An internal vendor gets Show rolls (despatch packing list). Any other vendor gets the
    // outside-roll entry grid: type, Excel import, F6/F8/F9. Both write the roll card.
    // The MRN line is the only warehouse add.
    // Loom items WIP00023, WIP00024, WIP00025, WIP00026 go to MISOutsideRollEntry.
    // Needle loom items WIP00032, WIP00033, WIP00034, SMFOO161 go to MISNeedleOutsideRollEntry.
    // Save also inserts Prod_RMD_InOut onto Roll Material.
    // Update and delete insert a new movement row. They stop if the roll has already left Roll Material.
    // Delete removes the card. Cancel keeps the card and moves it to MRN Cancelled. Uncancel moves it back.
    public class MrnRollMaterial
    {
        public const string Godown = "Roll Material Godown";
        public const string Cancelled = "MRN Cancelled";

        public class Line
        {
            public string ItemCode;
            public double Qty;
            public string Godown;
            public Line(string itemCode, double qty)
            {
                ItemCode = itemCode ?? "";
                Qty = qty;
                Godown = "";
            }
            public Line(string itemCode, double qty, string godown)
            {
                ItemCode = itemCode ?? "";
                Qty = qty;
                Godown = godown ?? "";
            }
        }

        class Box
        {
            public Panel Panel;
            public Button Arrow;
            public Button Remove;
            public ComboBox Item;
            public Label TypeText;
            public Label GridKg;
            public DataGridView Grid;
            public Button Show;
            public Button Import;
            public Button Template;
            public Button Clear;
            public Label Hint;
            public bool Open = true;
            public bool Entry;
            public bool GridReady;
            public int CopiedRow = -1;
            public string LoomType = "";
        }

        readonly Form form;
        readonly ComboBox godown;
        readonly Func<string> company;
        readonly Func<string> prodCode;
        readonly Func<string> party;
        readonly Func<string> bill;
        readonly Func<DateTime> entryDate;
        readonly Func<List<Line>> lines;
        readonly List<Box> boxes = new List<Box>();
        readonly Panel host = new Panel();
        readonly Panel scroller = new Panel();
        readonly Dictionary<Control, Point> originalPoints = new Dictionary<Control, Point>();
        readonly Dictionary<Control, Size> originalSizes = new Dictionary<Control, Size>();
        readonly Dictionary<Control, AnchorStyles> originalAnchors = new Dictionary<Control, AnchorStyles>();
        Label modeLabel;
        const int HostHeight = 340;
        const int BoxOpen = 250;
        const int BoxShut = 34;
        bool binding;
        bool remembered;
        bool placed;
        bool formAutoScroll;
        bool grewClient;
        VScrollBar pageScroll;
        bool entryMode;
        bool modeReady;
        string cachedParty = "";
        bool cachedInternal;
        bool partyCached;
        Size originalClient;
        static readonly string[] FabricTypes = new string[] {
            "TUBE", "FLAT", "CENTRE-CUT", "FLAT-GST", "TUBE-GST", "SULZER", "SPOUT", "LENO", "MOSQUITO",
            "26 VENT", "15 VENT", "13 VENT", "24 VENT RED", "FLAT BFL", "FLAT SPOUT", "11 VENT", "GUZZET",
            "CONDUCTIVE", "FLAT SPOUT RF", "14 VENT", "24 VENT", "CONDUCTIVE SPO", "TUBE CUT", "TUBE  SPOUT",
            "13 VENT BFL", "26 VENT W", "BFL", "13 VENT W", "11 VENT BFL", "21 VENT W", "FLAT TYPE-B",
            "10 VENT", "FLAT  SPOUT BFL", "FLAT BFL TYPE-B", "FLAT WITH HEAT CUT", "S. FABRIC", "C. FABRIC" };

        public MrnRollMaterial(Form form, ComboBox godown, Func<string> company, Func<string> prodCode, Func<string> party, Func<string> bill, Func<DateTime> entryDate, Func<List<Line>> lines)
        {
            this.form = form;
            this.godown = godown;
            this.company = company;
            this.prodCode = prodCode;
            this.party = party;
            this.bill = bill;
            this.entryDate = entryDate;
            this.lines = lines;

            Label title = new Label();
            title.AutoSize = false;
            title.Dock = DockStyle.Top;
            title.Height = 22;
            title.Padding = new Padding(8, 4, 8, 0);
            title.Text = "ROLL MATERIAL. One box per fabric item. v collapses a box. The receipt line adds the warehouse kilograms.";
            Panel bar = new Panel();
            bar.Dock = DockStyle.Top;
            bar.Height = 46;
            Button plus = new Button();
            plus.Text = "Add item";
            plus.Location = new Point(8, 11);
            plus.Size = new Size(88, 24);
            plus.Click += delegate { AddBox(); };
            modeLabel = new Label();
            modeLabel.Location = new Point(104, 4);
            modeLabel.Size = new Size(900, 38);
            modeLabel.TextAlign = ContentAlignment.MiddleLeft;
            modeLabel.Text = "Select the party. An internal vendor shows despatch rolls. Any other vendor opens the entry grid.";
            bar.Controls.Add(modeLabel);
            bar.Controls.Add(plus);

            scroller.Dock = DockStyle.Fill;
            scroller.AutoScroll = true;
            host.Height = HostHeight;
            host.Visible = false;
            host.BorderStyle = BorderStyle.FixedSingle;
            host.Controls.Add(scroller);
            host.Controls.Add(bar);
            host.Controls.Add(title);
            form.Controls.Add(host);
            godown.SelectedIndexChanged += delegate { Sync(); };
            form.Load += delegate { Sync(); };
            Control[] parties = form.Controls.Find("comboPartyName", true);
            if (parties.Length > 0 && parties[0] is ComboBox)
            {
                ComboBox partyBox = (ComboBox)parties[0];
                partyBox.SelectedIndexChanged += delegate { Sync(); };
                partyBox.Leave += delegate { Sync(); };
            }
            AddBox();
            Sync();
        }

        public void Sync()
        {
            if (IsRollGodown())
                Place();
            else
                Restore();
            ApplyParty();
        }

        void Remember()
        {
            if (remembered)
                return;
            originalClient = form.ClientSize;
            formAutoScroll = form.AutoScroll;
            foreach (Control control in form.Controls)
            {
                if (control == host)
                    continue;
                originalPoints[control] = control.Location;
                originalSizes[control] = control.Size;
                originalAnchors[control] = control.Anchor;
            }
            remembered = true;
        }

        DataGrid ItemGrid()
        {
            Control[] named = form.Controls.Find("dataGrid1", false);
            if (named.Length > 0 && named[0] is DataGrid)
                return (DataGrid)named[0];
            foreach (Control control in form.Controls)
            {
                if (control is DataGrid)
                    return (DataGrid)control;
            }
            return null;
        }

        // Top of Bill Details. The item grid is anchored to the bottom, so its Bottom is not a safe marker.
        int BillTop(DataGrid grid)
        {
            if (grid == null)
                return 0;
            Control[] tabs = form.Controls.Find("tabControl1", false);
            if (tabs.Length > 0 && tabs[0].Top > grid.Top)
                return tabs[0].Top;
            int top = 0;
            int bestHeight = 0;
            foreach (Control control in form.Controls)
            {
                if (control == grid || control == host)
                    continue;
                if (control.Top <= grid.Top + 80)
                    continue;
                if (control.Height > bestHeight)
                {
                    bestHeight = control.Height;
                    top = control.Top;
                }
            }
            return top;
        }

        void ReleaseBottomAnchors()
        {
            foreach (Control control in form.Controls)
            {
                if (control == host)
                    continue;
                AnchorStyles anchor = control.Anchor;
                if ((anchor & AnchorStyles.Bottom) != AnchorStyles.Bottom)
                    continue;
                Size size = control.Size;
                Point location = control.Location;
                control.Anchor = (anchor & ~AnchorStyles.Bottom) | AnchorStyles.Top;
                control.Location = location;
                control.Size = size;
            }
        }

        void PutHost(int top, int height)
        {
            host.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            host.BackColor = Color.White;
            host.SetBounds(6, top, Math.Max(200, form.ClientSize.Width - 24), height);
        }

        void ShiftBelow(int top)
        {
            foreach (KeyValuePair<Control, Point> pair in originalPoints)
            {
                if (pair.Value.Y >= top - 1)
                    pair.Key.Location = new Point(pair.Value.X, pair.Value.Y + HostHeight + 6);
            }
        }

        int ContentBottom()
        {
            int bottom = host.Bottom;
            foreach (Control control in form.Controls)
            {
                if (control != host && control.Bottom > bottom)
                    bottom = control.Bottom;
            }
            return bottom;
        }

        int ButtonRow()
        {
            DataGrid grid = ItemGrid();
            if (grid != null)
                return grid.Bottom + 4;
            int top = originalClient.Height;
            foreach (KeyValuePair<Control, Point> pair in originalPoints)
            {
                if (pair.Key.Height <= 45 && pair.Value.Y > originalClient.Height * 0.72 && pair.Value.Y < top)
                    top = pair.Value.Y;
            }
            return top;
        }

        bool AnchoredToBottom()
        {
            DataGrid grid = ItemGrid();
            if (grid != null && originalAnchors.ContainsKey(grid) && (originalAnchors[grid] & AnchorStyles.Bottom) == AnchorStyles.Bottom)
                return true;
            Control[] tabs = form.Controls.Find("tabControl1", false);
            if (tabs.Length > 0 && originalAnchors.ContainsKey(tabs[0]) && (originalAnchors[tabs[0]] & AnchorStyles.Bottom) == AnchorStyles.Bottom)
                return true;
            return false;
        }

        bool WithoutPoForm()
        {
            return form != null && form.Name == "frmStoreInwardsWithoutPO";
        }

        // Bill Details is not moved. The roll box is seated under Save, with no anchor so layout cannot pull it back to the top.
        void PlaceRollBelowBill()
        {
            ReleaseBottomAnchors();
            DataGrid grid = ItemGrid();
            if (grid != null && grid.Height > 240)
                grid.Height = 213;
            Control[] files = form.Controls.Find("lvTextFile", true);
            if (files.Length > 0 && files[0].Height > 200)
                files[0].Height = 188;
        }

        int BillBottom()
        {
            int bottom = 0;
            Control[] tabs = form.Controls.Find("tabControl1", true);
            if (tabs.Length > 0)
                bottom = tabs[0].Bottom;
            string[] names = new string[] { "btnSave", "btnUpdate", "btnInit", "btnCancel", "btnDelete", "button2" };
            for (int i = 0; i < names.Length; i++)
            {
                Control[] found = form.Controls.Find(names[i], true);
                if (found.Length > 0 && found[0].Bottom > bottom)
                    bottom = found[0].Bottom;
            }
            return bottom;
        }

        void KeepHostBelowBill()
        {
            int limit = BillBottom();
            if (limit < 100)
                limit = 626;
            Control parent = host.Parent;
            if (parent == null)
                parent = form;
            int width = parent.ClientSize.Width - 28;
            if (width < 400)
                width = 400;
            host.Anchor = AnchorStyles.None;
            host.SetBounds(6, limit + 10, width, HostHeight);
            // The receipt lives on the tab page, so the bar has to be on that page, not the hidden form.
            ScrollableControl page = parent as ScrollableControl;
            if (page == null)
                page = form;
            page.AutoScroll = false;
            page.AutoScroll = true;
            page.AutoScrollMinSize = new Size(10, host.Bottom + 30);
            host.Location = new Point(6, limit + 10);
            page.PerformLayout();
            ShowPageScroll(page);
        }

        void ShowPageScroll(ScrollableControl parent)
        {
            if (pageScroll == null || pageScroll.IsDisposed || pageScroll.Parent != parent)
            {
                if (pageScroll != null && !pageScroll.IsDisposed)
                    pageScroll.Dispose();
                pageScroll = new VScrollBar();
                pageScroll.Width = 18;
                pageScroll.Dock = DockStyle.Right;
                pageScroll.Scroll += delegate(object sender, ScrollEventArgs e)
                {
                    parent.AutoScrollPosition = new Point(0, e.NewValue);
                };
                parent.Controls.Add(pageScroll);
            }
            int view = parent.ClientSize.Height;
            if (view < 1)
                view = 1;
            int content = host.Bottom + 30;
            int max = content > view ? content : view + 1;
            pageScroll.Minimum = 0;
            pageScroll.SmallChange = 40;
            pageScroll.Maximum = max;
            pageScroll.LargeChange = Math.Max(1, Math.Min(view, max - 1));
            pageScroll.Visible = content > view + 8;
            pageScroll.BringToFront();
        }

        void Place()
        {
            Remember();
            if (!placed)
            {
                if (WithoutPoForm())
                {
                    form.SuspendLayout();
                    PlaceRollBelowBill();
                    placed = true;
                    form.ResumeLayout(true);
                }
                else
                {
                    int top = ButtonRow();
                    host.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                    host.BackColor = Color.White;
                    host.SetBounds(6, top, Math.Max(200, originalClient.Width - 12), HostHeight);
                    foreach (KeyValuePair<Control, Point> pair in originalPoints)
                    {
                        if (pair.Value.Y >= top - 1)
                            pair.Key.Location = new Point(pair.Value.X, pair.Value.Y + HostHeight + 6);
                    }
                    form.AutoScroll = true;
                    form.AutoScrollMinSize = new Size(0, originalClient.Height + HostHeight + 6);
                    form.ClientSize = new Size(originalClient.Width, originalClient.Height + HostHeight + 6);
                    grewClient = true;
                    placed = true;
                }
            }
            if (WithoutPoForm())
            {
                KeepHostBelowBill();
                host.Visible = true;
                return;
            }
            host.Visible = true;
            host.BringToFront();
        }

        void Restore()
        {
            if (!placed)
            {
                host.Visible = false;
                return;
            }
            form.SuspendLayout();
            host.Visible = false;
            host.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            foreach (KeyValuePair<Control, Point> pair in originalPoints)
            {
                pair.Key.Location = pair.Value;
                pair.Key.Size = originalSizes[pair.Key];
            }
            foreach (KeyValuePair<Control, AnchorStyles> pair in originalAnchors)
                pair.Key.Anchor = pair.Value;
            form.AutoScrollMinSize = Size.Empty;
            form.AutoScrollPosition = new Point(0, 0);
            if (grewClient)
                form.ClientSize = originalClient;
            grewClient = false;
            form.AutoScroll = formAutoScroll;
            placed = false;
            form.ResumeLayout(true);
        }

        public static string LoomTypeFor(string itemCode)
        {
            string code = (itemCode ?? "").Trim().ToUpper();
            if (code == "WIP00023" || code == "WIP00024" || code == "WIP00025" || code == "WIP00026")
                return "Loom";
            if (code == "WIP00032" || code == "WIP00033" || code == "WIP00034" || code == "SMFOO161")
                return "NeedleLoom";
            return "";
        }

        public bool Write(string srno)
        {
            if (!IsRollGodown())
                return true;
            string error;
            if (!CheckLines(out error))
            {
                MessageBox.Show(error);
                return false;
            }
            if (entryMode)
                return SaveEntered(srno);
            return SaveCards(srno, false);
        }

        public bool Replace(string srno)
        {
            if (!IsRollGodown())
                return true;
            if (!Release(srno, true))
                return false;
            string error;
            if (!CheckLines(out error))
            {
                MessageBox.Show(error);
                return false;
            }
            if (entryMode)
                return SaveEntered(srno);
            return SaveCards(srno, false);
        }

        public bool Release(string srno, bool removeCard)
        {
            return MoveAll(srno, Godown, Cancelled, removeCard);
        }

        public static bool ReleaseSaved(string srno, bool removeCard)
        {
            if (!SavedGodownIsRoll(srno))
                return true;
            return new MrnRollMaterial().MoveAll(srno, Godown, Cancelled, removeCard);
        }

        public static bool RestoreSaved(string srno)
        {
            if (!SavedGodownIsRoll(srno))
                return true;
            return new MrnRollMaterial().MoveAll(srno, Cancelled, Godown, false);
        }

        MrnRollMaterial()
        {
        }

        static bool SameGodown(string a, string b)
        {
            return string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
        }

        bool IsRollGodown()
        {
            if (godown != null && SameGodown(godown.Text, Godown))
                return true;
            if (lines == null)
                return false;
            foreach (Line line in lines())
            {
                if (SameGodown(line.Godown, Godown))
                    return true;
            }
            return false;
        }

        static bool SavedGodownIsRoll(string srno)
        {
            if (srno == null || srno.Trim().Length == 0)
                return false;
            if (!Database.OpenConnection(Utility.MaterialConnectionString))
                return false;
            string saved = Convert.ToString(Database.GetExecuteScalarCommand_return("select isnull(GodownName,'') from storeinwardspayment where srno='" + srno.Replace("'", "''") + "'"));
            if (string.Equals((saved ?? "").Trim(), Godown, StringComparison.OrdinalIgnoreCase))
                return true;
            try
            {
                object line = Database.GetExecuteScalarCommand_return("select count(*) from MRNLineGodown where SrNo='" + srno.Replace("'", "''") + "' and GodownName='" + Godown.Replace("'", "''") + "'");
                return Utility.SafeConvertToDouble(Convert.ToString(line)) > 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        bool CheckLines(out string error)
        {
            error = "";
            List<Line> grid = lines == null ? new List<Line>() : lines();
            foreach (Line line in grid)
            {
                if (line.Godown.Length > 0 && !SameGodown(line.Godown, Godown))
                    continue;
                if (LoomTypeFor(line.ItemCode).Length == 0 || Math.Abs(line.Qty) < 0.0001)
                    continue;
                Box box = FindBox(line.ItemCode);
                if (box == null || (entryMode ? box.Grid.Columns.Count == 0 : box.Grid.DataSource == null))
                {
                    error = entryMode
                        ? "Enter the rolls for " + line.ItemCode + ", or import the Excel."
                        : "Roll Material needs the rolls for " + line.ItemCode + ".";
                    return false;
                }
                if (entryMode)
                {
                    if (!CheckEntered(box, line, out error))
                        return false;
                    continue;
                }
                double net = CheckedNet(box.Grid);
                if (net < 0)
                {
                    error = "A roll on " + line.ItemCode + " has no weight.";
                    return false;
                }
                if (Math.Abs(Math.Round(net, 3) - Math.Round(line.Qty, 3)) > 0.05)
                {
                    error = "Ticked roll kg for " + line.ItemCode + " must equal the MRN accepted kg.";
                    return false;
                }
            }
            return true;
        }

        bool SaveCards(string srno, bool unused)
        {
            if (srno == null || srno.Trim().Length == 0)
            {
                MessageBox.Show("The MRN number is missing, so the rolls were not written.");
                return false;
            }
            string loomNo = "";
            string needleNo = "";
            bool loomReady = false;
            bool needleReady = false;
            double groupNo = 0;
            bool groupReady = false;
            foreach (Box box in boxes)
            {
                if (box.LoomType.Length == 0 || box.Grid.DataSource == null)
                    continue;
                if (CheckedNet(box.Grid) <= 0)
                    continue;
                string table = box.LoomType == "NeedleLoom" ? "MISNeedleOutsideRollEntry" : "MISOutsideRollEntry";
                int already = Convert.ToInt32(Database.GetExecuteNonQueryCommand_retrun("select count(*) from " + table + " where StoreInwardNo='" + srno.Replace("'", "''") + "' and FGITEMCODE='" + Convert.ToString(box.Item.SelectedValue).Replace("'", "''") + "'"));
                if (already > 0)
                {
                    MessageBox.Show("Rolls are already saved for this MRN and " + box.Item.Text + ".");
                    return false;
                }
                DataGridView grid = box.Grid;
                for (int i = 0; i < grid.Rows.Count; i++)
                {
                    if (grid.Rows[i].IsNewRow)
                        continue;
                    if (grid.Rows[i].Cells[0].Value == null || (bool)grid.Rows[i].Cells[0].Value != true)
                        continue;
                    string item = Convert.ToString(grid.Rows[i].Cells["FGItemCode"].Value);
                    if (item.Length == 0)
                    {
                        MessageBox.Show("Please Select FG Code");
                        return false;
                    }
                    string pre = box.LoomType == "NeedleLoom" ? needleNo : loomNo;
                    bool ready = box.LoomType == "NeedleLoom" ? needleReady : loomReady;
                    if (!ready)
                    {
                        pre = ProductionCommonFunction.RollNo(company(), box.LoomType == "NeedleLoom" ? "OutNeedleLoom" : "OutLoom", prodCode(), entryDate());
                        ready = true;
                    }
                    double rollIndex = Utility.SafeConvertToDouble(pre.Substring(pre.Length - 5));
                    string rollNo = pre;
                    if (box.LoomType == "Loom")
                    {
                        string lam = Convert.ToString(grid.Rows[i].Cells["LamRollNo"].Value);
                        string coated = Convert.ToString(grid.Rows[i].Cells["IsCoated"].Value);
                        if (lam.Length != 0 || coated.ToUpper() == "YES")
                            rollNo = pre + "L";
                        if (!groupReady)
                        {
                            groupNo = Utility.SafeConvertToDouble(Database.ExecuteScalar("select max(groupsrno)+1 from MISOutsideRollEntry"));
                            groupReady = true;
                        }
                        string inv = Convert.ToString(grid["InvNo", i].Value);
                        if (inv.Length == 0)
                            inv = bill();
                        Database.GetExecuteNonQueryCommand("insert into MISOutsideRollEntry (Material, PartyRollNo, RollNo, Size, Type, ReqGSM, Colour, Sector, Mesh, PartyName, MarketingInvNo, Quality, IsCoated, Metre, GrossWt, TareWt, NetWt, ActualGPM, ActualGSM, Remarks, Companyname, FromPartyName, InvNo, Sysdate, UserName, GroupSrno, RollIndex,FGItemCode,StoreInwardNo) values('"
                            + Sql(grid["Material", i].Value) + "','" + Sql(grid["PartyRollNo", i].Value) + "','" + Sql(rollNo) + "',"
                            + Num(grid["Size", i].Value) + ",'" + Sql(grid["Type", i].Value) + "','" + Sql(grid["reqGsm", i].Value) + "','"
                            + Sql(grid["Color", i].Value) + "','" + Sql(grid["Sector", i].Value) + "','" + Sql(grid["Mesh", i].Value) + "','"
                            + Sql(grid["ForPartyName", i].Value) + "','" + Sql(grid["PONO", i].Value) + "','" + Sql(grid["Quality", i].Value) + "','"
                            + Sql(grid["IsCoated", i].Value) + "'," + Num(grid["Meter", i].Value) + "," + Num(grid["GrossWt", i].Value) + ","
                            + Num(grid["TareWt", i].Value) + "," + Num(grid["NetWt", i].Value) + "," + Num(grid["ActualGPM", i].Value) + ",'"
                            + Sql(grid["ActualGSM", i].Value) + "','" + Sql(grid["Remarks", i].Value) + "','" + Sql(company()) + "','"
                            + Sql(party()) + "','" + Sql(inv) + "','" + entryDate().ToString("yyyy-MM-dd") + "','" + Sql(FrmMain.UserName) + "',"
                            + groupNo + "," + rollIndex + ",'" + Sql(item) + "','" + Sql(srno) + "')");
                    }
                    else
                    {
                        Database.GetExecuteNonQueryCommand("insert into MISNeedleOutsideRollEntry(PartyRollNo, RollNo, Size, ReqGPM, color, Marking, Quality, NetWt, Remarks, Companyname, sysdate, Partyname, Invno, RollIndex, Party_Name, MarkatingInvNo,vUserName,FGITEMCODE,StoreInwardNo) values('"
                            + Sql(grid["PartyRollNo", i].Value) + "','" + Sql(pre) + "'," + Num(grid["Size", i].Value) + ",'"
                            + Sql(grid["reqGsm", i].Value) + "','" + Sql(grid["Color", i].Value) + "','" + Sql(grid["Type", i].Value) + "','"
                            + Sql(grid["Quality", i].Value) + "'," + Num(grid["NetWt", i].Value) + ",'" + Sql(grid["Remarks", i].Value) + "','"
                            + Sql(company()) + "','" + entryDate().ToString("yyyy-MM-dd") + "','" + Sql(party()) + "','"
                            + Sql(grid["InvNo", i].Value) + "'," + rollIndex + ",'" + Sql(grid["ForPartyName", i].Value) + "','"
                            + Sql(grid["PONO", i].Value) + "','" + Sql(FrmMain.UserName) + "','" + Sql(item) + "','" + Sql(srno) + "')");
                        rollNo = pre;
                    }
                    Database.GetExecuteNonQueryCommand("Update MISRollforDespatch set isFreeze='true' where transid='" + Sql(grid.Rows[i].Cells["transid"].Value) + "'");
                    InsertMove(company(), rollNo, item, box.LoomType, "", Godown, Utility.SafeConvertToDouble(grid["NetWt", i].Value), Utility.SafeConvertToDouble(grid["ActualGSM", i].Value), Utility.SafeConvertToDouble(grid["Meter", i].Value));
                    pre = Next(pre);
                    if (box.LoomType == "NeedleLoom")
                    {
                        needleNo = pre;
                        needleReady = ready;
                    }
                    else
                    {
                        loomNo = pre;
                        loomReady = ready;
                    }
                }
            }
            return true;
        }

        bool MoveAll(string srno, string fromGodown, string toGodown, bool removeCard)
        {
            if (srno == null || srno.Trim().Length == 0)
                return true;
            string co = CompanyOf(srno);
            if (co.Length == 0)
                co = company == null ? "" : company();
            foreach (string table in new string[] { "MISOutsideRollEntry", "MISNeedleOutsideRollEntry" })
            {
                string type = table == "MISNeedleOutsideRollEntry" ? "NeedleLoom" : "Loom";
                DataTable cards = Database.GetDataTable("select RollNo, FGItemCode, NetWt from " + table + " where StoreInwardNo='" + srno.Replace("'", "''") + "'" + (co.Length == 0 ? "" : " and Companyname='" + co.Replace("'", "''") + "'"));
                if (cards == null)
                    continue;
                foreach (DataRow row in cards.Rows)
                {
                    string roll = Convert.ToString(row["RollNo"]);
                    string item = Convert.ToString(row["FGItemCode"]);
                    if (!MoveOne(co, roll, type, fromGodown, toGodown, item, Utility.SafeConvertToDouble(row["NetWt"])))
                    {
                        MessageBox.Show("Roll " + roll + " is no longer on " + fromGodown + ". This MRN was not changed.");
                        return false;
                    }
                }
                if (removeCard)
                    Database.GetExecuteNonQueryCommand("delete from " + table + " where StoreInwardNo='" + srno.Replace("'", "''") + "'" + (co.Length == 0 ? "" : " and Companyname='" + co.Replace("'", "''") + "'"));
            }
            return true;
        }

        bool MoveOne(string co, string roll, string type, string fromGodown, string toGodown, string item, double net)
        {
            DataTable latest = Database.GetDataTable("select top 1 vToGodown, vFromGodown, fPendingQty, iQty, iActualGSM, iMeter, vItemName, vCategory, vRollType, oldstandno, newstandno, oldrackno, newrackno, IsNM from Prod_RMD_InOut where vCompanyName='"
                + co.Replace("'", "''") + "' and vItemCode='" + roll.Replace("'", "''") + "' and vType='" + type + "' order by iSrNo desc");
            if (latest == null || latest.Rows.Count == 0)
            {
                if (toGodown == Godown)
                    InsertMove(co, roll, item, type, fromGodown, toGodown, net, 0, 0);
                return true;
            }
            string now = Convert.ToString(latest.Rows[0]["vToGodown"]).Trim();
            if (!string.Equals(now, fromGodown, StringComparison.OrdinalIgnoreCase))
                return string.Equals(now, toGodown, StringComparison.OrdinalIgnoreCase);
            DataRow a = latest.Rows[0];
            Database.GetExecuteNonQueryCommand("insert into Prod_RMD_InOut (vCompanyName,iQty,vFromGodown,vToGodown,vItemCode,vItemName,dSysdate,iActualGSM,iMeter,vUserName,vType,vCategory,vRollType,vStatus,fPendingQty,dModifyDate,oldstandno,newstandno,oldrackno,newrackno,IsNM,FGITEMCODE) values('"
                + co.Replace("'", "''") + "'," + Num(a["iQty"]) + ",'" + fromGodown.Replace("'", "''") + "','" + toGodown.Replace("'", "''") + "','"
                + roll.Replace("'", "''") + "','" + Sql(a["vItemName"]) + "',GETDATE()," + Num(a["iActualGSM"]) + "," + Num(a["iMeter"]) + ",'"
                + Sql(FrmMain.UserName) + "','" + type + "','" + Sql(a["vCategory"]) + "','" + Sql(a["vRollType"]) + "','Approved',"
                + Num(a["fPendingQty"]) + ",GETDATE(),'" + Sql(a["oldstandno"]) + "','" + Sql(a["newstandno"]) + "','" + Sql(a["oldrackno"]) + "','"
                + Sql(a["newrackno"]) + "','" + Sql(a["IsNM"]) + "','" + item.Replace("'", "''") + "')");
            return true;
        }

        static void InsertMove(string co, string roll, string item, string type, string fromGodown, string toGodown, double net, double gsm, double meter)
        {
            Database.GetExecuteNonQueryCommand("insert into Prod_RMD_InOut (vCompanyName,iQty,vFromGodown,vToGodown,vItemCode,vItemName,dSysdate,iActualGSM,iMeter,vUserName,vType,vStatus,fPendingQty,dModifyDate,FGITEMCODE) values('"
                + co.Replace("'", "''") + "'," + net + ",'" + fromGodown.Replace("'", "''") + "','" + toGodown.Replace("'", "''") + "','"
                + roll.Replace("'", "''") + "','" + roll.Replace("'", "''") + "',GETDATE()," + gsm + "," + meter + ",'"
                + (FrmMain.UserName ?? "").Replace("'", "''") + "','" + type + "','Approved'," + net + ",GETDATE(),'" + item.Replace("'", "''") + "')");
        }

        static string CompanyOf(string srno)
        {
            object value = Database.GetExecuteScalarCommand_return("select top 1 CompanyName from storeinwardspayment where srno='" + srno.Replace("'", "''") + "'");
            return Convert.ToString(value);
        }

        void AddBox()
        {
            Box box = new Box();
            box.Panel = new Panel();
            box.Panel.Height = BoxOpen;
            box.Panel.Dock = DockStyle.Top;
            box.Panel.BorderStyle = BorderStyle.FixedSingle;
            TableLayoutPanel header = new TableLayoutPanel();
            header.Dock = DockStyle.Top;
            header.Height = 32;
            header.ColumnCount = 6;
            header.RowCount = 1;
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32F));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40F));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110F));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130F));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32F));
            box.Arrow = new Button();
            box.Arrow.Text = "v";
            box.Arrow.Dock = DockStyle.Fill;
            box.Arrow.Margin = new Padding(2);
            box.Arrow.Click += delegate { Toggle(box); };
            Label itemLabel = new Label();
            itemLabel.Text = "Item";
            itemLabel.Dock = DockStyle.Fill;
            itemLabel.TextAlign = ContentAlignment.MiddleLeft;
            box.Item = new ComboBox();
            box.Item.DropDownStyle = ComboBoxStyle.DropDownList;
            box.Item.Dock = DockStyle.Fill;
            box.Item.Margin = new Padding(2, 4, 2, 2);
            box.Item.DropDown += delegate { Rebind(box); };
            box.Item.SelectedIndexChanged += delegate { ItemChanged(box); };
            box.TypeText = new Label();
            box.TypeText.Text = "Type";
            box.TypeText.Dock = DockStyle.Fill;
            box.TypeText.TextAlign = ContentAlignment.MiddleLeft;
            box.GridKg = new Label();
            box.GridKg.Text = "MRN kg";
            box.GridKg.Dock = DockStyle.Fill;
            box.GridKg.TextAlign = ContentAlignment.MiddleLeft;
            box.Remove = new Button();
            box.Remove.Text = "x";
            box.Remove.Dock = DockStyle.Fill;
            box.Remove.Margin = new Padding(2);
            box.Remove.Click += delegate { RemoveBox(box); };
            header.Controls.Add(box.Arrow, 0, 0);
            header.Controls.Add(itemLabel, 1, 0);
            header.Controls.Add(box.Item, 2, 0);
            header.Controls.Add(box.TypeText, 3, 0);
            header.Controls.Add(box.GridKg, 4, 0);
            header.Controls.Add(box.Remove, 5, 0);
            FlowLayoutPanel tools = new FlowLayoutPanel();
            tools.Dock = DockStyle.Top;
            tools.Height = 30;
            tools.WrapContents = false;
            tools.Padding = new Padding(4, 3, 4, 0);
            box.Show = new Button();
            box.Show.Text = "Show rolls";
            box.Show.Size = new Size(92, 24);
            box.Show.Click += delegate { LoadRolls(box); };
            box.Import = new Button();
            box.Import.Text = "Import Excel";
            box.Import.Size = new Size(96, 24);
            box.Import.Click += delegate { ImportExcel(box); };
            box.Template = new Button();
            box.Template.Text = "Template";
            box.Template.Size = new Size(84, 24);
            box.Template.Click += delegate { DownloadTemplate(box); };
            box.Clear = new Button();
            box.Clear.Text = "Clear";
            box.Clear.Size = new Size(64, 24);
            box.Clear.Click += delegate { ClearEntry(box); };
            box.Hint = new Label();
            box.Hint.AutoSize = true;
            box.Hint.Padding = new Padding(8, 6, 0, 0);
            box.Hint.Text = "F6 copies the row above. F8 copies. F9 pastes a new row. Net = gross - tare.";
            tools.Controls.Add(box.Show);
            tools.Controls.Add(box.Import);
            tools.Controls.Add(box.Template);
            tools.Controls.Add(box.Clear);
            tools.Controls.Add(box.Hint);
            box.Grid = new DataGridView();
            box.Grid.Dock = DockStyle.Fill;
            box.Grid.ScrollBars = ScrollBars.Both;
            box.Grid.BackgroundColor = Color.White;
            box.Grid.RowHeadersWidth = 28;
            box.Grid.AllowUserToAddRows = false;
            box.Grid.DataError += delegate(object sender, DataGridViewDataErrorEventArgs e) { e.ThrowException = false; };
            box.Grid.KeyDown += delegate(object sender, KeyEventArgs e) { EntryKey(box, e); };
            box.Grid.CellEndEdit += delegate { RecalcRow(box); };
            box.Panel.Controls.Add(box.Grid);
            box.Panel.Controls.Add(tools);
            box.Panel.Controls.Add(header);
            UseMode(box);
            boxes.Add(box);
            scroller.Controls.Add(box.Panel);
            scroller.Controls.SetChildIndex(box.Panel, 0);
            BindItems(box);
        }

        void RemoveBox(Box box)
        {
            if (boxes.Count <= 1)
                return;
            boxes.Remove(box);
            scroller.Controls.Remove(box.Panel);
            box.Panel.Dispose();
        }

        void Toggle(Box box)
        {
            box.Open = !box.Open;
            box.Grid.Visible = box.Open;
            box.Show.Visible = box.Open && !entryMode;
            box.Import.Visible = box.Open && entryMode;
            box.Template.Visible = box.Open && entryMode;
            box.Clear.Visible = box.Open && entryMode;
            box.Hint.Visible = box.Open && entryMode;
            box.Arrow.Text = box.Open ? "v" : ">";
            box.Panel.Height = box.Open ? BoxOpen : BoxShut;
        }

        void BindItems(Box box)
        {
            binding = true;
            DataTable table = new DataTable();
            table.Columns.Add("ItemCode");
            table.Columns.Add("ItemName");
            if (lines != null)
            {
                foreach (Line line in lines())
                {
                    if (line.Godown.Length > 0 && !SameGodown(line.Godown, Godown))
                        continue;
                    if (LoomTypeFor(line.ItemCode).Length == 0)
                        continue;
                    table.Rows.Add(line.ItemCode, line.ItemCode);
                }
            }
            box.Item.DataSource = table;
            box.Item.DisplayMember = "ItemName";
            box.Item.ValueMember = "ItemCode";
            box.Item.SelectedIndex = -1;
            box.LoomType = "";
            box.TypeText.Text = "Type";
            binding = false;
        }

        void Rebind(Box box)
        {
            string keep = Convert.ToString(box.Item.SelectedValue);
            BindItems(box);
            if (keep.Length > 0)
                box.Item.SelectedValue = keep;
        }

        void ItemChanged(Box box)
        {
            if (binding)
                return;
            string code = Convert.ToString(box.Item.SelectedValue);
            if (code.Length == 0 || code == "System.Data.DataRowView")
                return;
            foreach (Box other in boxes)
            {
                if (other != box && string.Equals(Convert.ToString(other.Item.SelectedValue), code, StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show("This item is already on another row.");
                    binding = true;
                    box.Item.SelectedIndex = -1;
                    binding = false;
                    return;
                }
            }
            box.LoomType = LoomTypeFor(code);
            box.TypeText.Text = box.LoomType == "NeedleLoom" ? "Needle loom" : "Loom";
            if (box.Entry)
                StampItem(box);
            double qty = 0;
            if (lines != null)
            {
                foreach (Line line in lines())
                {
                    if (string.Equals(line.ItemCode, code, StringComparison.OrdinalIgnoreCase))
                        qty += line.Qty;
                }
            }
            box.GridKg.Text = "MRN kg " + Math.Round(qty, 3);
        }

        Box FindBox(string itemCode)
        {
            foreach (Box box in boxes)
            {
                if (string.Equals(Convert.ToString(box.Item.SelectedValue), itemCode, StringComparison.OrdinalIgnoreCase))
                    return box;
            }
            return null;
        }

        static readonly string[] RollViewColumns = new string[] {
            "Material", "Despatch RollNo", "LamRollNo", "PartyRollNo", "RollNo", "Size", "Type", "reqGsm", "Color", "Sector", "Mesh", "Quality", "IsCoated", "Meter", "GrossWt", "TareWt", "NetWt", "ActualGPM", "ActualGSM", "sysdate", "Remarks", "TransId", "ForPartyName", "PONO", "LoomType", "FGItemCode", "InvNo" };

        static DataColumn FindCol(DataTable data, string name)
        {
            if (data == null || name == null)
                return null;
            foreach (DataColumn column in data.Columns)
            {
                if (string.Equals(column.ColumnName, name, StringComparison.OrdinalIgnoreCase))
                    return column;
            }
            return null;
        }

        static bool Ticked(DataRow row, DataColumn column)
        {
            if (column == null || row[column] == DBNull.Value)
                return false;
            string text = Convert.ToString(row[column]).Trim();
            return text == "1" || string.Equals(text, "true", StringComparison.OrdinalIgnoreCase) || string.Equals(text, "yes", StringComparison.OrdinalIgnoreCase);
        }

        static DataTable RollView(DataTable data)
        {
            DataTable view = new DataTable();
            view.Columns.Add("Tick", typeof(bool));
            foreach (string name in RollViewColumns)
            {
                DataColumn src = FindCol(data, name);
                Type type = typeof(string);
                if (src != null && src.DataType != typeof(bool))
                    type = src.DataType;
                view.Columns.Add(name, type);
            }
            foreach (DataRow row in data.Rows)
            {
                DataRow dest = view.NewRow();
                dest["Tick"] = Ticked(row, FindCol(data, "#"));
                foreach (string name in RollViewColumns)
                {
                    DataColumn src = FindCol(data, name);
                    if (src == null || row[src] == DBNull.Value)
                        continue;
                    if (src.DataType == typeof(bool))
                        dest[name] = Convert.ToString(row[src]);
                    else
                        dest[name] = row[src];
                }
                view.Rows.Add(dest);
            }
            return view;
        }

        void LoadRolls(Box box)
        {
            try
            {
                if (box.LoomType.Length == 0)
                {
                    MessageBox.Show("Select an item first.");
                    return;
                }
                if (!Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    MessageBox.Show("The material database is not open, so the rolls could not be loaded.");
                    return;
                }
                string code = Convert.ToString(box.Item.SelectedValue).Replace("'", "''");
                string co = (company() ?? "").Trim().Replace("'", "''");
                string inv = (bill() ?? "").Trim().Replace("'", "''");
                DataTable data = Database.GetDataTable("select * from vw_Prod_OutsideRollInternal where RTRIM(ReceivingCompany)=RTRIM('" + co
                    + "') and RTRIM(Invno)=RTRIM('" + inv + "') and FGItemCode='" + code + "' and LoomType='" + box.LoomType.Replace("'", "''") + "'");
                if (data == null || data.Rows.Count == 0)
                {
                    box.Grid.DataSource = null;
                    MessageBox.Show("No rolls found for " + box.Item.Text + " on bill " + (bill() ?? "").Trim() + ".");
                    return;
                }
                DataTable view = RollView(data);
                box.Grid.AutoGenerateColumns = true;
                box.Grid.DataSource = null;
                box.Grid.Columns.Clear();
                box.Grid.DataSource = view;
                if (box.Grid.Columns.Count > 0)
                {
                    box.Grid.Columns[0].HeaderText = "Tick";
                    box.Grid.Columns[0].Width = 48;
                    for (int c = 1; c < box.Grid.Columns.Count; c++)
                        box.Grid.Columns[c].ReadOnly = true;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        static double CheckedNet(DataGridView grid)
        {
            double total = 0;
            for (int i = 0; i < grid.Rows.Count; i++)
            {
                if (grid.Rows[i].IsNewRow)
                    continue;
                if (Convert.ToString(grid.Rows[i].Cells["Netwt"].Value).Length == 0)
                    return -1;
                if (grid.Rows[i].Cells[0].Value != null && (bool)grid.Rows[i].Cells[0].Value)
                    total += Utility.SafeConvertToDouble(grid.Rows[i].Cells["Netwt"].Value);
            }
            return total;
        }

        void ApplyParty()
        {
            string name = party == null ? "" : (party() ?? "").Trim();
            bool entered = name.Length > 0 && !PartyIsInternal(name);
            if (modeLabel != null)
            {
                if (name.Length == 0)
                    modeLabel.Text = "Select the party. An internal vendor shows despatch rolls. Any other vendor opens the entry grid.";
                else if (entered)
                    modeLabel.Text = "Third party. Type each roll or import Excel. F6 copies the row above, F8 copies, F9 pastes. Entered kg must equal the MRN kg.";
                else
                    modeLabel.Text = "Internal vendor. Show rolls lists that company's packing list. Tick the rolls. Ticked kg must equal the MRN kg.";
            }
            if (modeReady && entered == entryMode)
            {
                foreach (Box box in boxes)
                    ShowTools(box);
                return;
            }
            entryMode = entered;
            modeReady = true;
            foreach (Box box in boxes)
                UseMode(box);
        }

        bool PartyIsInternal(string name)
        {
            if (partyCached && string.Equals(cachedParty, name, StringComparison.OrdinalIgnoreCase))
                return cachedInternal;
            cachedParty = name;
            partyCached = true;
            cachedInternal = false;
            try
            {
                if (!Database.OpenConnection(Utility.MaterialConnectionString))
                    return false;
                object count = Database.GetExecuteScalarCommand_return("select count(*) from InternalVendor where FirmName='" + name.Replace("'", "''") + "'");
                cachedInternal = Utility.SafeConvertToDouble(Convert.ToString(count)) > 0;
            }
            catch (Exception)
            {
                cachedInternal = false;
            }
            return cachedInternal;
        }

        void UseMode(Box box)
        {
            box.Entry = entryMode;
            box.CopiedRow = -1;
            ShowTools(box);
            if (entryMode)
                BuildEntry(box);
            else
            {
                box.Grid.AutoGenerateColumns = true;
                box.Grid.DataSource = null;
                box.Grid.Columns.Clear();
                box.Grid.AllowUserToAddRows = false;
            }
            box.GridReady = true;
        }

        void ShowTools(Box box)
        {
            bool open = box.Open;
            box.Show.Visible = open && !entryMode;
            box.Import.Visible = open && entryMode;
            box.Template.Visible = open && entryMode;
            box.Clear.Visible = open && entryMode;
            box.Hint.Visible = open && entryMode;
        }

        void BuildEntry(Box box)
        {
            DataGridView grid = box.Grid;
            grid.DataSource = null;
            grid.Columns.Clear();
            grid.AllowUserToAddRows = true;
            grid.AutoGenerateColumns = false;
            AddCombo(grid, "Material", "Material", 64, new string[] { "PP", "HD", "RP", "Liner" });
            AddText(grid, "PartyRollNo", "Party Roll No", 96, false);
            AddText(grid, "RollNo", "ROLL No", 120, true);
            AddText(grid, "Size", "Size(cm)", 58, false);
            AddCombo(grid, "Type", "Type", 100, FabricTypes);
            AddText(grid, "ReqGSM", "ReqGSM", 58, false);
            AddList(grid, "Colour", "Colour", 110, "select distinct color from( select distinct LTRIM(RTRIM(color)) AS color from MISLoomColorMaster union all select distinct LTRIM(RTRIM(Colour)) from MISOutsideRollEntry where Sysdate>='2021-04-01' )A where isnull(a.Color,'')<>'' and ISNUMERIC(Color)=0 and len(a.color)>1 order by 1", "color");
            AddList(grid, "Sector", "Sector", 80, "select sectorname from sectormaster order by sectorname", "sectorname");
            AddText(grid, "Mesh", "Mesh", 70, false);
            AddText(grid, "PartyName", "PartyName", 140, false);
            AddText(grid, "MarketingInvNo", "MarketingInvNo", 110, false);
            AddText(grid, "Quality", "Quality", 150, true);
            AddCombo(grid, "IsCoated", "IsCoated", 64, new string[] { "YES", "NO" });
            AddText(grid, "Metre", "Metre", 60, false);
            AddText(grid, "GrossWt", "GrossWt", 64, false);
            AddText(grid, "TareWt", "TareWt", 58, false);
            AddText(grid, "NetWt", "NetWt", 64, true);
            AddText(grid, "ActualGPM", "ActualGPM", 72, true);
            AddText(grid, "ActualGSM", "ActualGSM", 72, true);
            AddText(grid, "Remarks", "Remarks", 90, false);
            AddText(grid, "NewRackNo", "New Rack No", 80, false);
            AddText(grid, "NewStandNo", "New Stand No", 84, false);
            AddText(grid, "FGCode", "FG Code", 80, true);
            DataGridViewTextBoxColumn hidden = AddText(grid, "TransId", "TransId", 40, true);
            hidden.Visible = false;
            grid.Columns["Material"].Frozen = true;
            grid.Columns["PartyRollNo"].Frozen = true;
            StampItem(box);
        }

        static DataGridViewTextBoxColumn AddText(DataGridView grid, string name, string header, int width, bool readOnly)
        {
            DataGridViewTextBoxColumn column = new DataGridViewTextBoxColumn();
            column.Name = name;
            column.HeaderText = header;
            column.Width = width;
            column.ReadOnly = readOnly;
            grid.Columns.Add(column);
            return column;
        }

        static void AddCombo(DataGridView grid, string name, string header, int width, string[] items)
        {
            DataGridViewComboBoxColumn column = new DataGridViewComboBoxColumn();
            column.Name = name;
            column.HeaderText = header;
            column.Width = width;
            column.FlatStyle = FlatStyle.Flat;
            for (int i = 0; i < items.Length; i++)
                column.Items.Add(items[i]);
            grid.Columns.Add(column);
        }

        static void AddList(DataGridView grid, string name, string header, int width, string sql, string field)
        {
            DataGridViewComboBoxColumn column = new DataGridViewComboBoxColumn();
            column.Name = name;
            column.HeaderText = header;
            column.Width = width;
            column.FlatStyle = FlatStyle.Flat;
            try
            {
                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    DataTable table = Database.GetDataTable(sql);
                    if (table != null)
                    {
                        foreach (DataRow row in table.Rows)
                        {
                            string value = Convert.ToString(row[field]).Trim();
                            if (value.Length > 0 && !column.Items.Contains(value))
                                column.Items.Add(value);
                        }
                    }
                }
            }
            catch (Exception)
            {
            }
            grid.Columns.Add(column);
        }

        static void EnsureItem(DataGridView grid, string name, string value)
        {
            if (value == null || value.Trim().Length == 0)
                return;
            DataGridViewComboBoxColumn column = grid.Columns[name] as DataGridViewComboBoxColumn;
            if (column != null && !column.Items.Contains(value))
                column.Items.Add(value);
        }

        void StampItem(Box box)
        {
            if (!box.Entry || box.Grid.Columns.Count == 0)
                return;
            string code = Convert.ToString(box.Item.SelectedValue);
            if (code == "System.Data.DataRowView")
                code = "";
            for (int i = 0; i < box.Grid.Rows.Count; i++)
            {
                if (box.Grid.Rows[i].IsNewRow)
                    continue;
                box.Grid.Rows[i].Cells["FGCode"].Value = code;
            }
        }

        void ClearEntry(Box box)
        {
            if (!box.Entry)
                return;
            box.Grid.Rows.Clear();
            box.CopiedRow = -1;
            ShowEnteredKg(box);
        }

        void DownloadTemplate(Box box)
        {
            DataTable table = new DataTable();
            foreach (DataGridViewColumn column in box.Grid.Columns)
            {
                string header = column.HeaderText.ToLower();
                if (header == "netwt" || header == "actualgpm" || header == "actualgsm" || header == "roll no")
                    continue;
                if (!column.Visible)
                    continue;
                table.Columns.Add(column.HeaderText);
            }
            Export.ToFile(table);
        }

        void ImportExcel(Box box)
        {
            if (!box.Entry)
                return;
            if (box.LoomType.Length == 0)
            {
                MessageBox.Show("Select an item first.");
                return;
            }
            OpenFileDialog dialog = new OpenFileDialog();
            dialog.Title = "Open Excel File";
            dialog.Filter = "Excel File|*.csv;*.xls;*.xlsx";
            if (dialog.ShowDialog() != DialogResult.OK)
                return;
            try
            {
                DataTable table = ReadSheet(dialog.FileName);
                if (table == null || table.Rows.Count == 0)
                {
                    MessageBox.Show("The file has no rows.");
                    return;
                }
                box.Grid.Rows.Clear();
                for (int r = 0; r < table.Rows.Count; r++)
                {
                    int row = box.Grid.Rows.Add();
                    foreach (DataGridViewColumn column in box.Grid.Columns)
                    {
                        if (!column.Visible || column.ReadOnly)
                            continue;
                        int source = ColumnIndex(table, column.HeaderText);
                        if (source < 0)
                            continue;
                        string value = Convert.ToString(table.Rows[r][source]).Trim();
                        if (column.Name == "IsCoated")
                            value = value.ToUpper();
                        EnsureItem(box.Grid, column.Name, value);
                        box.Grid.Rows[row].Cells[column.Name].Value = value;
                    }
                    ApplyMath(box.Grid.Rows[row]);
                }
                FillRollNumbers(box);
                StampItem(box);
                ShowEnteredKg(box);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        static int ColumnIndex(DataTable table, string header)
        {
            for (int i = 0; i < table.Columns.Count; i++)
            {
                if (string.Equals(table.Columns[i].ColumnName.Trim(), header, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        static DataTable ReadSheet(string path)
        {
            string ext = Path.GetExtension(path).ToLower();
            if (ext == ".csv")
                return ReadCsv(path);
            string connectionText = ext == ".xlsx"
                ? "Provider=Microsoft.ACE.OLEDB.12.0;Data Source=" + path + ";Extended Properties='Excel 12.0;HDR=YES;IMEX=1;';"
                : "Provider=Microsoft.Jet.OLEDB.4.0;Data Source=" + path + ";Extended Properties='Excel 8.0;HDR=Yes;IMEX=1';";
            using (OleDbConnection connection = new OleDbConnection(connectionText))
            {
                connection.Open();
                DataTable schema = connection.GetOleDbSchemaTable(OleDbSchemaGuid.Tables, null);
                string sheet = schema.Rows[0]["TABLE_NAME"].ToString();
                using (OleDbDataAdapter adapter = new OleDbDataAdapter("SELECT * FROM [" + sheet + "]", connection))
                {
                    DataTable table = new DataTable();
                    adapter.Fill(table);
                    return table;
                }
            }
        }

        static DataTable ReadCsv(string path)
        {
            string[] lines = File.ReadAllLines(path);
            DataTable table = new DataTable();
            if (lines.Length == 0)
                return table;
            string[] headers = lines[0].Split(',');
            for (int i = 0; i < headers.Length; i++)
                table.Columns.Add(headers[i].Trim().Trim('"'));
            for (int r = 1; r < lines.Length; r++)
            {
                if (lines[r].Trim().Length == 0)
                    continue;
                string[] cells = lines[r].Split(',');
                DataRow row = table.NewRow();
                int n = cells.Length < headers.Length ? cells.Length : headers.Length;
                for (int c = 0; c < n; c++)
                    row[c] = cells[c].Trim().Trim('"');
                table.Rows.Add(row);
            }
            return table;
        }

        void EntryKey(Box box, KeyEventArgs e)
        {
            if (!box.Entry || box.Grid.CurrentCell == null)
                return;
            try
            {
                int row = box.Grid.CurrentCell.RowIndex;
                if (e.KeyData == Keys.F6 && row > 0 && !box.Grid.Rows[row - 1].IsNewRow)
                {
                    CopyEntryCells(box.Grid.Rows[row - 1], box.Grid.Rows[row]);
                    ApplyMath(box.Grid.Rows[row]);
                    e.Handled = true;
                }
                else if (e.KeyData == Keys.F8 && !box.Grid.Rows[row].IsNewRow)
                {
                    box.CopiedRow = row;
                    e.Handled = true;
                }
                else if (e.KeyData == Keys.F9 && box.CopiedRow >= 0 && box.CopiedRow < box.Grid.Rows.Count)
                {
                    DataGridViewRow source = box.Grid.Rows[box.CopiedRow];
                    if (CellText(source, "Material").Length == 0 || CellText(source, "PartyRollNo").Length == 0)
                        return;
                    int added = box.Grid.Rows.Add();
                    CopyEntryCells(source, box.Grid.Rows[added]);
                    ApplyMath(box.Grid.Rows[added]);
                    FillRollNumbers(box);
                    StampItem(box);
                    ShowEnteredKg(box);
                    e.Handled = true;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        static void CopyEntryCells(DataGridViewRow from, DataGridViewRow to)
        {
            string[] names = new string[] { "Material", "Size", "Type", "ReqGSM", "Colour", "Sector", "Mesh", "PartyName", "MarketingInvNo", "Quality", "IsCoated", "Metre", "GrossWt" };
            for (int i = 0; i < names.Length; i++)
                to.Cells[names[i]].Value = from.Cells[names[i]].Value;
        }

        void RecalcRow(Box box)
        {
            if (!box.Entry || box.Grid.CurrentCell == null)
                return;
            int row = box.Grid.CurrentCell.RowIndex;
            if (row < 0 || box.Grid.Rows[row].IsNewRow)
                return;
            ApplyMath(box.Grid.Rows[row]);
            ShowEnteredKg(box);
        }

        static void ApplyMath(DataGridViewRow row)
        {
            double gross = Utility.SafeConvertToDouble(row.Cells["GrossWt"].Value);
            double tare = Utility.SafeConvertToDouble(row.Cells["TareWt"].Value);
            double net = gross - tare;
            row.Cells["NetWt"].Value = net.ToString("0.###");
            double metre = Utility.SafeConvertToDouble(row.Cells["Metre"].Value);
            double size = Utility.SafeConvertToDouble(row.Cells["Size"].Value);
            double gpm = metre == 0 ? 0 : (net / metre) * 1000;
            string type = CellText(row, "Type").Trim().ToUpper();
            double gsm = 0;
            if (size != 0)
                gsm = (type == "FLAT" || type == "FLAT-GZT") ? (gpm / size) * 100 : (gpm / (size * 2)) * 100;
            row.Cells["ActualGPM"].Value = Math.Round(gpm, 2).ToString();
            row.Cells["ActualGSM"].Value = Math.Round(gsm, 2).ToString();
            if (CellText(row, "Material").Length > 0 && CellText(row, "Size").Length > 0 && CellText(row, "Type").Length > 0 && CellText(row, "Colour").Length > 0)
                row.Cells["Quality"].Value = CellText(row, "Material") + " " + CellText(row, "Size") + " " + CellText(row, "Type") + " " + CellText(row, "Colour");
            if (CellText(row, "Remarks").Trim().Length == 0)
                row.Cells["Remarks"].Value = ".";
        }

        void FillRollNumbers(Box box)
        {
            string pre = "";
            for (int i = 0; i < box.Grid.Rows.Count; i++)
            {
                if (box.Grid.Rows[i].IsNewRow)
                    continue;
                if (CellText(box.Grid.Rows[i], "PartyRollNo").Length == 0)
                    continue;
                if (CellText(box.Grid.Rows[i], "RollNo").Length > 0)
                {
                    pre = CellText(box.Grid.Rows[i], "RollNo");
                    continue;
                }
                if (pre.Length == 0)
                    pre = ProductionCommonFunction.RollNo(company(), box.LoomType == "NeedleLoom" ? "OutNeedleLoom" : "OutLoom", prodCode(), entryDate());
                else
                    pre = Next(pre);
                box.Grid.Rows[i].Cells["RollNo"].Value = pre;
            }
        }

        void ShowEnteredKg(Box box)
        {
            double qty = 0;
            string code = Convert.ToString(box.Item.SelectedValue);
            if (lines != null && code.Length > 0 && code != "System.Data.DataRowView")
            {
                foreach (Line line in lines())
                {
                    if (string.Equals(line.ItemCode, code, StringComparison.OrdinalIgnoreCase))
                        qty += line.Qty;
                }
            }
            double entered = 0;
            if (box.Entry)
            {
                for (int i = 0; i < box.Grid.Rows.Count; i++)
                {
                    if (!box.Grid.Rows[i].IsNewRow && CellText(box.Grid.Rows[i], "PartyRollNo").Length > 0)
                        entered += Utility.SafeConvertToDouble(box.Grid.Rows[i].Cells["NetWt"].Value);
                }
            }
            box.GridKg.Text = "MRN " + Math.Round(qty, 3).ToString("0.000") + "  Rolls " + Math.Round(entered, 3).ToString("0.000");
        }

        bool CheckEntered(Box box, Line line, out string error)
        {
            error = "";
            int count = 0;
            double total = 0;
            for (int i = 0; i < box.Grid.Rows.Count; i++)
            {
                DataGridViewRow row = box.Grid.Rows[i];
                if (row.IsNewRow || CellText(row, "PartyRollNo").Length == 0)
                    continue;
                ApplyMath(row);
                string[] required = new string[] { "Material", "PartyRollNo", "Size", "Type", "ReqGSM", "Colour", "Sector", "Mesh", "PartyName", "MarketingInvNo", "Quality", "IsCoated", "Metre", "GrossWt", "TareWt", "Remarks" };
                for (int c = 0; c < required.Length; c++)
                {
                    if (CellText(row, required[c]).Trim().Length == 0)
                    {
                        error = "A roll on " + line.ItemCode + " is missing " + box.Grid.Columns[required[c]].HeaderText + ".";
                        return false;
                    }
                }
                for (int j = i + 1; j < box.Grid.Rows.Count; j++)
                {
                    if (!box.Grid.Rows[j].IsNewRow && string.Equals(CellText(row, "PartyRollNo"), CellText(box.Grid.Rows[j], "PartyRollNo"), StringComparison.OrdinalIgnoreCase))
                    {
                        error = "Party roll number " + CellText(row, "PartyRollNo") + " is repeated.";
                        return false;
                    }
                }
                count++;
                total += Utility.SafeConvertToDouble(row.Cells["NetWt"].Value);
            }
            if (count == 0)
            {
                error = "Enter the rolls for " + line.ItemCode + ", or import the Excel.";
                return false;
            }
            if (Math.Abs(Math.Round(total, 3) - Math.Round(line.Qty, 3)) > 0.05)
            {
                error = "Entered roll kg for " + line.ItemCode + " must equal the MRN accepted kg.";
                return false;
            }
            return true;
        }

        bool SaveEntered(string srno)
        {
            if (srno == null || srno.Trim().Length == 0)
            {
                MessageBox.Show("The MRN number is missing, so the rolls were not written.");
                return false;
            }
            string loomNo = "";
            string needleNo = "";
            bool loomReady = false;
            bool needleReady = false;
            double groupNo = 0;
            bool groupReady = false;
            foreach (Box box in boxes)
            {
                if (!box.Entry || box.LoomType.Length == 0)
                    continue;
                string item = Convert.ToString(box.Item.SelectedValue);
                if (item.Length == 0 || item == "System.Data.DataRowView")
                    continue;
                string table = box.LoomType == "NeedleLoom" ? "MISNeedleOutsideRollEntry" : "MISOutsideRollEntry";
                int already = Convert.ToInt32(Database.GetExecuteNonQueryCommand_retrun("select count(*) from " + table + " where StoreInwardNo='" + srno.Replace("'", "''") + "' and FGITEMCODE='" + item.Replace("'", "''") + "'"));
                if (already > 0)
                {
                    MessageBox.Show("Rolls are already saved for this MRN and " + box.Item.Text + ".");
                    return false;
                }
                FillRollNumbers(box);
                for (int i = 0; i < box.Grid.Rows.Count; i++)
                {
                    DataGridViewRow row = box.Grid.Rows[i];
                    if (row.IsNewRow || CellText(row, "PartyRollNo").Length == 0)
                        continue;
                    ApplyMath(row);
                    string pre = box.LoomType == "NeedleLoom" ? needleNo : loomNo;
                    bool ready = box.LoomType == "NeedleLoom" ? needleReady : loomReady;
                    if (!ready)
                    {
                        pre = ProductionCommonFunction.RollNo(company(), box.LoomType == "NeedleLoom" ? "OutNeedleLoom" : "OutLoom", prodCode(), entryDate());
                        ready = true;
                    }
                    double rollIndex = Utility.SafeConvertToDouble(pre.Substring(pre.Length - 5));
                    string rollNo = pre;
                    if (box.LoomType == "Loom")
                    {
                        if (CellText(row, "IsCoated").ToUpper() == "YES")
                            rollNo = pre + "L";
                        if (!groupReady)
                        {
                            groupNo = Utility.SafeConvertToDouble(Database.ExecuteScalar("select ISNULL(MAX(groupsrno),0)+1 from MISOutsideRollEntry"));
                            groupReady = true;
                        }
                        string inv = bill == null ? "" : bill();
                        Database.GetExecuteNonQueryCommand("insert into MISOutsideRollEntry (Material, PartyRollNo, RollNo, Size, Type, ReqGSM, Colour, Sector, Mesh, PartyName, MarketingInvNo, Quality, IsCoated, Metre, GrossWt, TareWt, NetWt, ActualGPM, ActualGSM, Remarks, Companyname, FromPartyName, InvNo, Sysdate, UserName, GroupSrno, RollIndex,FGItemCode,StoreInwardNo) values('"
                            + Sql(row.Cells["Material"].Value) + "','" + Sql(row.Cells["PartyRollNo"].Value) + "','" + Sql(rollNo) + "',"
                            + Num(row.Cells["Size"].Value) + ",'" + Sql(row.Cells["Type"].Value) + "','" + Sql(row.Cells["ReqGSM"].Value) + "','"
                            + Sql(row.Cells["Colour"].Value) + "','" + Sql(row.Cells["Sector"].Value) + "','" + Sql(row.Cells["Mesh"].Value) + "','"
                            + Sql(row.Cells["PartyName"].Value) + "','" + Sql(row.Cells["MarketingInvNo"].Value) + "','" + Sql(row.Cells["Quality"].Value) + "','"
                            + Sql(row.Cells["IsCoated"].Value) + "'," + Num(row.Cells["Metre"].Value) + "," + Num(row.Cells["GrossWt"].Value) + ","
                            + Num(row.Cells["TareWt"].Value) + "," + Num(row.Cells["NetWt"].Value) + "," + Num(row.Cells["ActualGPM"].Value) + ",'"
                            + Sql(row.Cells["ActualGSM"].Value) + "','" + Sql(row.Cells["Remarks"].Value) + "','" + Sql(company()) + "','"
                            + Sql(party()) + "','" + Sql(inv) + "','" + entryDate().ToString("yyyy-MM-dd") + "','" + Sql(FrmMain.UserName) + "',"
                            + groupNo + "," + rollIndex + ",'" + Sql(item) + "','" + Sql(srno) + "')");
                        string trans = CellText(row, "TransId");
                        if (trans.Length > 0)
                            Database.GetExecuteNonQueryCommand("Update MISRollforDespatch set isFreeze='true' where transid='" + Sql(trans) + "'");
                        int journalNo = Convert.ToInt32(Database.GetExecuteNonQueryCommand_retrun("select max(transid) from MISOutsideRollEntry"));
                        WriteJournal(journalNo, item, Utility.SafeConvertToDouble(row.Cells["NetWt"].Value), rollNo);
                    }
                    else
                    {
                        Database.GetExecuteNonQueryCommand("insert into MISNeedleOutsideRollEntry(PartyRollNo, RollNo, Size, ReqGPM, color, Marking, Quality, NetWt, Remarks, Companyname, sysdate, Partyname, Invno, RollIndex, Party_Name, MarkatingInvNo,vUserName,FGITEMCODE,StoreInwardNo) values('"
                            + Sql(row.Cells["PartyRollNo"].Value) + "','" + Sql(pre) + "'," + Num(row.Cells["Size"].Value) + ",'"
                            + Sql(row.Cells["ReqGSM"].Value) + "','" + Sql(row.Cells["Colour"].Value) + "','" + Sql(row.Cells["Type"].Value) + "','"
                            + Sql(row.Cells["Quality"].Value) + "'," + Num(row.Cells["NetWt"].Value) + ",'" + Sql(row.Cells["Remarks"].Value) + "','"
                            + Sql(company()) + "','" + entryDate().ToString("yyyy-MM-dd") + "','" + Sql(party()) + "','"
                            + Sql(bill()) + "'," + rollIndex + ",'" + Sql(row.Cells["PartyName"].Value) + "','"
                            + Sql(row.Cells["MarketingInvNo"].Value) + "','" + Sql(FrmMain.UserName) + "','" + Sql(item) + "','" + Sql(srno) + "')");
                        rollNo = pre;
                    }
                    InsertMove(company(), rollNo, item, box.LoomType, "", Godown, Utility.SafeConvertToDouble(row.Cells["NetWt"].Value), Utility.SafeConvertToDouble(row.Cells["ActualGSM"].Value), Utility.SafeConvertToDouble(row.Cells["Metre"].Value));
                    Database.GetExecuteNonQueryCommand("update prod_rmd_inout set newstandno='" + Sql(row.Cells["NewStandNo"].Value) + "',newrackno='" + Sql(row.Cells["NewRackNo"].Value)
                        + "' where vitemcode='" + Sql(rollNo) + "' and vToGodown='Roll Material Godown' and vType = '" + box.LoomType + "' and vcompanyname='" + Sql(company()) + "'");
                    pre = Next(pre);
                    if (box.LoomType == "NeedleLoom")
                    {
                        needleNo = pre;
                        needleReady = ready;
                    }
                    else
                    {
                        loomNo = pre;
                        loomReady = ready;
                    }
                }
            }
            return true;
        }

        void WriteJournal(int journalNo, string item, double net, string rollNo)
        {
            string itemName = item;
            try
            {
                object found = Database.GetExecuteScalarCommand_return("select top 1 ItemName from item where itemcode='" + item.Replace("'", "''") + "' and companyname='" + Sql(company()) + "'");
                if (Convert.ToString(found).Length > 0)
                    itemName = Convert.ToString(found);
            }
            catch (Exception)
            {
            }
            Database.mycommand = new System.Data.SqlClient.SqlCommand();
            Database.mycommand.Parameters.Clear();
            Database.mycommand.CommandType = CommandType.StoredProcedure;
            Database.mycommand.Connection = Database.myconn;
            Database.mycommand.Transaction = Database.mytransaction;
            Database.mycommand.CommandText = "Insert_StockJournal";
            Database.mycommand.Parameters.AddWithValue("@stock_journal_no", journalNo);
            Database.mycommand.Parameters.AddWithValue("@sysdate", entryDate().ToString("yyyy-MM-dd"));
            Database.mycommand.Parameters.AddWithValue("@companyname", company());
            Database.mycommand.Parameters.AddWithValue("@type", "OProduction");
            Database.mycommand.Parameters.AddWithValue("@itemname", itemName);
            Database.mycommand.Parameters.AddWithValue("@qty", net);
            Database.mycommand.Parameters.AddWithValue("@rate", 0);
            Database.mycommand.Parameters.AddWithValue("@amount", 0);
            Database.mycommand.Parameters.AddWithValue("@unit", "KGS");
            Database.mycommand.Parameters.AddWithValue("@yr", frmDefaultVale.Year);
            Database.mycommand.Parameters.AddWithValue("@recordlogid", journalNo);
            Database.mycommand.Parameters.AddWithValue("@srno", journalNo);
            Database.mycommand.Parameters.AddWithValue("@itemcode", item);
            Database.mycommand.Parameters.AddWithValue("@rollno", rollNo);
            Database.mycommand.Parameters.AddWithValue("@plantname", "OLoom");
            Database.mycommand.ExecuteNonQuery();
        }

        static string CellText(DataGridViewRow row, string name)
        {
            return Convert.ToString(row.Cells[name].Value);
        }

        static string Next(string roll)
        {
            double index = Utility.SafeConvertToDouble(roll.Substring(roll.Length - 5));
            return roll.Substring(0, roll.Length - 5) + string.Format("{0:00000.#}", index + 1);
        }

        static string Sql(object value)
        {
            return Convert.ToString(value).Replace("'", "''");
        }

        static string Num(object value)
        {
            double number = Utility.SafeConvertToDouble(value);
            return number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
