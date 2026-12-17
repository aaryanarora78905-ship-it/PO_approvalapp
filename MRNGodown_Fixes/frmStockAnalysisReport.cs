using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.Globalization;

// STOCK-BOOK COPY — do not compile next to the original.
// Item-wise Enter shows godown book lines and rolls under each godown.
// Closing is WareHouse.StkInHand; roll lines follow the transfer screen (Aditya, 17 Dec 2026).
// Deploy SP_STOCKANALYSIS_BOOK_DTL.sql before using this copy.
namespace ERP
{
    public partial class frmStockAnalysisReport : Form
    {
        filter.filterData filterData;
        DataSet dsdsop = new DataSet();
        DataSet dsall = new DataSet();
        DataGridView bookLines;
        int bookRow = -1;
        int bookRowHeight = 22;
        const int bookPanelHeight = 180;

        public frmStockAnalysisReport()
        {
            InitializeComponent();
            bookLines = new DataGridView();
            bookLines.Visible = false;
            bookLines.ReadOnly = true;
            bookLines.AllowUserToAddRows = false;
            bookLines.AllowUserToDeleteRows = false;
            bookLines.RowHeadersVisible = false;
            bookLines.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            bookLines.BackgroundColor = Color.White;
            bookLines.BorderStyle = BorderStyle.FixedSingle;
            dataGridView1.Controls.Add(bookLines);
            dataGridView1.RowHeaderMouseClick += new DataGridViewCellMouseEventHandler(BookHeaderClick);
            dataGridView1.CellPainting += new DataGridViewCellPaintingEventHandler(BookHeaderPaint);
            dataGridView1.Scroll += new ScrollEventHandler(BookScroll);
            form_Load();
        }

        public void form_Load()
        {
            filterData = new filter.filterData(dataGridView1);
            AccountCommonFunction.BindComboCompanyMulti(comboCompanyName, true);
            comboCompanyName.Text = frmDefaultVale.CompanyName;
        }


        public void FillProductionStock(DateTime dtfrom, DateTime dtto)
        {
            CloseBook();
            try
            {
                DataTable CompanyList = new DataTable("CompanyList");
                CompanyList.Columns.Add("StringValue");
                for (int j = 0; j < comboCompanyName.CheckedItems.Count; j++)
                {
                    CompanyList.Rows.Add(comboCompanyName.CheckedItems[j].ToString());
                }
                DataTable CompanyName = CompanyList;
                DataSet dsdsop = new DataSet();
                int rept = 0;
                if (radioButton1.Checked)
                    rept = 0;
                if (radioButton2.Checked)
                    rept = 1;
                if (radioButton3.Checked)
                    rept = 2;

                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    if (checkBox1.Checked)
                    {
                        dsdsop = Database.GetDataSet("SP_STOCKANALYSIS_RPT_PROD_CONS ", CommandType.StoredProcedure,
                            new Database.Parameter("@companyname", CompanyName),
                            new Database.Parameter("@DateFrom", dtfrom.ToString("yyyy-MM-dd")),
                            new Database.Parameter("@DateTo", dtto.ToString("yyyy-MM-dd")),
                            new Database.Parameter("@RptType", rept)
                            );
                    }
                    else
                    { 
                        dsdsop = Database.GetDataSet("SP_STOCKANALYSIS_RPT_ALL_BOOK", CommandType.StoredProcedure,
                                 new Database.Parameter("@companyname", CompanyName),
                                 new Database.Parameter("@DateFrom", dtfrom.ToString("yyyy-MM-dd")),
                                 new Database.Parameter("@DateTo", dtto.ToString("yyyy-MM-dd")),
                                 new Database.Parameter("@RptType", rept)
                                 );
                    }
                }

                dsall = dsdsop;

                dataGridView1.DataSource = null;

                dataGridView1.DataSource = (checkBox1.Checked == true ? dsdsop.Tables[0] : dsdsop.Tables[1]);
                //if (radioButton1.Checked)
                //    dataGridView1.DataSource = dsdsop.Tables[1];
                //else if (radioButton2.Checked)
                //    dataGridView1.DataSource = dsdsop.Tables[2];
                //else
                //    dataGridView1.DataSource = dsdsop.Tables[3];
                foreach (DataGridViewColumn col in this.dataGridView1.Columns)
                {
                    try
                    {
                        if (col.Name.ToLower().Contains("date"))
                        {
                            dataGridView1.Columns[col.Index].DefaultCellStyle.Format = mmCommonFunction.ERPDateSettings();
                        }
                        else
                        {
                            double result;
                            string v = Convert.ToString(dataGridView1[col.Index, 0].Value);
                            if (double.TryParse(v, out result))
                            {
                                dataGridView1.Columns[col.Index].DefaultCellStyle.Alignment = DataGridViewContentAlignment.BottomRight;
                            }
                        }
                    }
                    catch (Exception ex)
                    {

                    }
                }
                foreach (DataGridViewRow row in this.dataGridView1.Rows)
                {
                    if (Convert.ToString(row.Cells[0].Value).ToString().Contains("Total"))
                    {
                        row.DefaultCellStyle.BackColor = Color.RoyalBlue;
                        row.DefaultCellStyle.ForeColor = Color.White;
                    }
                    else if (Convert.ToString(row.Cells[1].Value).ToString().Contains("Total"))
                    {
                        row.DefaultCellStyle.BackColor = Color.RoyalBlue;
                        row.DefaultCellStyle.ForeColor = Color.White;
                    }
                }

                foreach (DataGridViewRow row in this.dataGridView2.Rows)
                {
                    if (Convert.ToString(row.Cells[0].Value).ToString().Contains("Total"))
                    {
                        row.DefaultCellStyle.BackColor = Color.RoyalBlue;
                        row.DefaultCellStyle.ForeColor = Color.White;
                    }
                    else if (Convert.ToString(row.Cells[1].Value).ToString().Contains("Total"))
                    {
                        row.DefaultCellStyle.BackColor = Color.RoyalBlue;
                        row.DefaultCellStyle.ForeColor = Color.White;
                    }
                }

                if (radioButton1.Checked)
                {
                    dataGridView1.Columns[2].Frozen = true;
                }
                if (radioButton2.Checked)
                {
                    dataGridView1.Columns[3].Frozen = true;
                }
                if (radioButton3.Checked)
                {
                    dataGridView1.Columns[1].Frozen = true;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString());
            }
        }

        private void button1_Click(object sender, EventArgs e)
        {
            FillProductionStock(dtFrom.Value, dateTimeDateTo.Value);
        }

        private static bool HasText(string value)
        {
            return value != null && value.Trim().Length > 0;
        }

        private bool BookItemRow(int row)
        {
            if (!radioButton2.Checked || row < 0 || row >= dataGridView1.Rows.Count)
                return false;
            if (dataGridView1.Rows[row].IsNewRow)
                return false;
            string itemname = Convert.ToString(dataGridView1.Rows[row].Cells[3].Value);
            return HasText(itemname) && itemname.IndexOf("Total") < 0;
        }

        private void BookHeaderPaint(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.ColumnIndex != -1 || e.RowIndex < 0 || !BookItemRow(e.RowIndex))
                return;
            e.PaintBackground(e.ClipBounds, true);
            string mark = e.RowIndex == bookRow ? "-" : "+";
            TextRenderer.DrawText(e.Graphics, mark, dataGridView1.Font, e.CellBounds, Color.Black,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            e.Handled = true;
        }

        private void BookHeaderClick(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.ColumnIndex != -1 || !BookItemRow(e.RowIndex))
                return;
            ToggleBook(e.RowIndex);
        }

        private void BookScroll(object sender, ScrollEventArgs e)
        {
            PlaceBook();
        }

        private void CloseBook()
        {
            if (bookRow >= 0 && bookRow < dataGridView1.Rows.Count)
                dataGridView1.Rows[bookRow].Height = bookRowHeight;
            bookRow = -1;
            bookLines.Visible = false;
            bookLines.DataSource = null;
        }

        private void ToggleBook(int row)
        {
            if (bookRow == row)
            {
                CloseBook();
                dataGridView1.Invalidate();
                return;
            }
            CloseBook();
            bookRowHeight = dataGridView1.Rows[row].Height;
            if (bookRowHeight < 18)
                bookRowHeight = 22;
            dataGridView1.Rows[row].Height = bookRowHeight + bookPanelHeight;
            bookRow = row;
            try
            {
                LoadBook(row);
            }
            catch (Exception ex)
            {
                CloseBook();
                MessageBox.Show(ex.Message);
                return;
            }
            PlaceBook();
            bookLines.Visible = true;
            bookLines.BringToFront();
            dataGridView1.Invalidate();
        }

        private void PlaceBook()
        {
            if (bookRow < 0 || bookRow >= dataGridView1.Rows.Count)
                return;
            Rectangle rect = dataGridView1.GetRowDisplayRectangle(bookRow, false);
            if (rect.Height <= bookRowHeight)
            {
                bookLines.Visible = false;
                return;
            }
            bookLines.SetBounds(rect.Left + 4, rect.Top + bookRowHeight, Math.Max(200, rect.Width - 8), bookPanelHeight - 6);
            bookLines.Visible = true;
        }

        private void LoadBook(int row)
        {
            string company = Convert.ToString(dataGridView1.Rows[row].Cells[0].Value);
            string itemName = Convert.ToString(dataGridView1.Rows[row].Cells[3].Value);
            string itemCode = "";
            if (dataGridView1.Columns.Contains("ItemCode"))
                itemCode = Convert.ToString(dataGridView1.Rows[row].Cells["ItemCode"].Value).Trim();
            if (!HasText(itemCode))
                itemCode = Convert.ToString(Database.GetExecuteNonQueryCommand_retrun(
                    "select top 1 ItemCode from Item with (nolock) where CompanyName='" + company.Replace("'", "''")
                    + "' and ItemName='" + itemName.Replace("'", "''") + "' and ToDate is null")).Trim();
            if (!HasText(itemCode))
            {
                MessageBox.Show("Item code was not found for " + itemName);
                return;
            }
            DataSet lines = Database.GetDataSet("SP_STOCKANALYSIS_BOOK_DTL", CommandType.StoredProcedure,
                new Database.Parameter("@CompanyName", company),
                new Database.Parameter("@ItemCode", itemCode),
                new Database.Parameter("@AsOf", dateTimeDateTo.Value.ToString("yyyy-MM-dd")));

            DataTable show = new DataTable();
            show.Columns.Add("Place");
            show.Columns.Add("RollNo");
            show.Columns.Add("Kg");
            show.Columns.Add("Note");
            foreach (DataRow place in lines.Tables[0].Rows)
            {
                string name = Convert.ToString(place["Place"]);
                decimal kg = Convert.ToDecimal(place["Kg"]);
                string note = lines.Tables[0].Columns.Contains("Note") ? Convert.ToString(place["Note"]) : "";
                if (name == "Total" || lines.Tables.Count < 2)
                {
                    show.Rows.Add(name, "", kg.ToString("0.000"), note);
                    continue;
                }
                DataRow[] rolls = lines.Tables[1].Select("Place='" + name.Replace("'", "''") + "'");
                if (rolls.Length > 0 && note.Length > 0)
                    show.Rows.Add(name, "", kg.ToString("0.000"), note);
                if (rolls.Length > 0)
                {
                    foreach (DataRow roll in rolls)
                        show.Rows.Add(name, roll["RollNo"], Convert.ToDecimal(roll["Kg"]).ToString("0.000"), "");
                }
                else
                    show.Rows.Add(name, "", kg.ToString("0.000"), note);
            }
            bookLines.DataSource = show;
        }

        private void dataGridView1_KeyDown(object sender, KeyEventArgs e)
        {
            try
            {
                if (dataGridView1.CurrentCell == null) return;

                if (e.KeyCode == Keys.Enter)
                {
                    try
                    {
                        //TabClass.OpenForm(new FrmWareHouseTransferNew(Convert.ToDateTime("2010-01-01"), dt.Date, "", comboItemName.Text));
                        string grpname = Convert.ToString(dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[2].Value);
                        string itemname = "";
                        string comp = Convert.ToString(dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[0].Value);
                        FrmMisStokAnlyDtl.IsClick = true;
                        FrmMisStokAnlyDtl.Date1 = dtFrom.Value;
                        FrmMisStokAnlyDtl.Date2 = dateTimeDateTo.Value;
                        if (radioButton2.Checked)
                            itemname = Convert.ToString(dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[3].Value);

                        if (grpname.Contains("Fabric") && dataGridView1.Columns[dataGridView1.CurrentCell.ColumnIndex].Name.Contains("Cl."))
                            TabClass.OpenForm(new FrmWareHouseTransferNew(Convert.ToDateTime("2010-01-01"), dateTimeDateTo.Value, "", grpname));
                        else
                            TabClass.OpenForm(new FrmMisStokAnlyDtl(dsall, grpname, itemname));
                    }
                    catch (Exception ex)
                    {
                        ErrorMessageBox.Show(ex);
                    }
                }
                if (e.KeyCode == Keys.D)
                {
                    try
                    {
                        if (dataGridView1.Rows.Count > 1)
                        {
                            string Category = Convert.ToString(dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[0].Value);

                            string subgroupname = Convert.ToString(dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[3].Value);

                            DataTable dt = new DataTable();

                            if (Category == "Sales")
                            {
                                if (comboCompanyName.Text.Contains("*"))
                                {
                                    Database.myreader = Database.GetExecuteReaderCommand("select * from vw_Sales_EBIDTA with(nolock) where"
                                     + " invdate between '" + dtFrom.Value.ToString("yyyy-MM-dd")
                                     + "' and '" + dateTimeDateTo.Value.ToString("yyyy-MM-dd") + "' and subgroupname = '" + subgroupname + "' order by invdate desc");
                                    dt.Load(Database.myreader);
                                }
                                else
                                {
                                    string st  = "select * from vw_Sales_EBIDTA with(nolock) where"
                                     + " companyname in('" + comboCompanyName.Text + "') and invdate between '" + dtFrom.Value.ToString("yyyy-MM-dd")
                                     + "' and '" + dateTimeDateTo.Value.ToString("yyyy-MM-dd") + "' and subgroupname = '" + subgroupname + "' order by invdate desc";
                                    
                                    Database.myreader = Database.GetExecuteReaderCommand(st);
                                    dt.Load(Database.myreader);
                                }
                            }
                            else
                            {
                                if (comboCompanyName.Text.Contains("*"))
                                {
                                    Database.myreader = Database.GetExecuteReaderCommand("select * from vw_purchase_EBIDTA with(nolock) where"
                                    + " invdate between '" + dtFrom.Value.ToString("yyyy-MM-dd")
                                    + "' and '" + dateTimeDateTo.Value.ToString("yyyy-MM-dd") + "' and subgroupname = '" + subgroupname + "' order by invdate desc");
                                    dt.Load(Database.myreader);
                                }
                                else
                                {
                                    Database.myreader = Database.GetExecuteReaderCommand("select * from vw_purchase_EBIDTA with(nolock) where"
                                     + " companyname in('" + comboCompanyName.Text + "') and invdate between '" + dtFrom.Value.ToString("yyyy-MM-dd")
                                     + "' and '" + dateTimeDateTo.Value.ToString("yyyy-MM-dd") + "' and subgroupname = '" + subgroupname + "' order by invdate desc");
                                    dt.Load(Database.myreader);
                                }
                            }

                            dataGridView1.DataSource = dt;

                        }
                    }
                    catch (Exception ex)
                    {
                    }
                }


                if (e.KeyCode == Keys.Escape)
                {
                    groupBox1.Visible = false;
                }
                if (e.KeyCode == Keys.E)
                {
                    groupBox1.Visible = true;
                    try
                    {
                        if (dataGridView1.Rows.Count > 1)
                        {
                            string companyname = Convert.ToString(dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[0].Value);
                            string subgroupname = Convert.ToString(dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[2].Value);

                            DataSet dsdsop = new DataSet();
                            dsdsop = Database.GetDataSet("SP_Expense_EBIDTA_Subgroupname ", CommandType.StoredProcedure,
                                       new Database.Parameter("@companyname", companyname),
                                       new Database.Parameter("@subgroupname", subgroupname),
                                       new Database.Parameter("@DateFrom", dtFrom.Value.ToString("yyyy-MM-dd")),
                                       new Database.Parameter("@DateTo", dateTimeDateTo.Value.ToString("yyyy-MM-dd"))
                                       );

                            dataGridView2.DataSource = null;
                            dataGridView2.DataSource = dsdsop.Tables[0];

                            dataGridView2.Columns[0].Width = 200;
                            dataGridView2.Columns[1].Width = 100;
                            dataGridView2.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
                            foreach (DataGridViewColumn col in this.dataGridView2.Columns)
                            {
                                try
                                {

                                    double result;
                                    string v = Convert.ToString(dataGridView2[col.Index, 0].Value);
                                    if (double.TryParse(v, out result))
                                        dataGridView2.Columns[col.Index].DefaultCellStyle.Alignment = DataGridViewContentAlignment.BottomRight;
                                }
                                catch (Exception ex)
                                {

                                }
                            }
                            for (int i = 0; i < dataGridView2.Rows.Count - 1; i++)
                            {
                                if (dataGridView2.Rows[i].Cells[2].Value.ToString() == "")
                                {
                                    dataGridView2.Rows[i].DefaultCellStyle.Font = new Font(dataGridView2.Font, FontStyle.Bold);

                                    dataGridView2.Rows[i].DefaultCellStyle.BackColor = System.Drawing.Color.GreenYellow;

                                }
                            }
                        }
                            
                    }
                    catch (Exception ex)
                    {
                    }
                }

            }
            catch (Exception ex)
            {
                MessageBox.Show("Problem with dataGridView1_KeyDown :" + ex.Message);
            }
        }

        private void button2_Click(object sender, EventArgs e)
        {
            try
            {
                Database.OpenConnection(Utility.MaterialConnectionString);

                DataTable CompanyList = new DataTable("CompanyList");
                CompanyList.Columns.Add("StringValue");
                for (int j = 0; j < comboCompanyName.CheckedItems.Count; j++)
                {
                    CompanyList.Rows.Add(comboCompanyName.CheckedItems[j].ToString());
                }
                DataTable CompanyName = CompanyList;
                DataSet dsdsop = new DataSet();

                dsdsop = Database.GetDataSet("SP_Sales_EBIDTA", CommandType.StoredProcedure,
                           new Database.Parameter("@companyname", CompanyName),
                           new Database.Parameter("@DateFrom", dtFrom.Value.ToString("yyyy-MM-dd")),
                           new Database.Parameter("@DateTo", dateTimeDateTo.Value.ToString("yyyy-MM-dd"))
                           );

                dataGridView1.DataSource = null;
                dataGridView1.DataSource = dsdsop.Tables[0];

                foreach (DataGridViewColumn col in this.dataGridView1.Columns)
                {
                    try
                    {
                        if (col.Name.ToLower().Contains("date"))
                        {
                            dataGridView1.Columns[col.Index].DefaultCellStyle.Format = mmCommonFunction.ERPDateSettings();
                        }
                        else
                        {
                            double result;
                            string v = Convert.ToString(dataGridView1[col.Index, 0].Value);
                            if (double.TryParse(v, out result))
                            {
                                dataGridView1.Columns[col.Index].DefaultCellStyle.Alignment = DataGridViewContentAlignment.BottomRight;
                            }
                            
                        }
                    }
                          

                    catch (Exception ex)
                    {

                    }
                }

                for (int i= 0;i < dataGridView1.Rows.Count-1; i++)
                {
                    if (dataGridView1.Rows[i].Cells[2].Value.ToString() == "")
                    {
                        dataGridView1.Rows[i].DefaultCellStyle.Font = new Font(dataGridView1.Font, FontStyle.Bold);

                        dataGridView1.Rows[i].DefaultCellStyle.BackColor = System.Drawing.Color.GreenYellow;

                    }
                }
               

                
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString());
            }
        }

        private void radioButton1_CheckedChanged(object sender, EventArgs e)
        {

        }

        private void button3_Click(object sender, EventArgs e)
        {
            try
            {
                Database.OpenConnection(Utility.MaterialConnectionString);

                DataTable CompanyList = new DataTable("CompanyList");
                CompanyList.Columns.Add("StringValue");
                for (int j = 0; j < comboCompanyName.CheckedItems.Count; j++)
                {
                    CompanyList.Rows.Add(comboCompanyName.CheckedItems[j].ToString());
                }
                DataTable CompanyName = CompanyList;
                DataSet dsdsop = new DataSet();

                dsdsop = Database.GetDataSet("SP_Purchase_EBIDTA ", CommandType.StoredProcedure,
                           new Database.Parameter("@companyname", CompanyName),
                           new Database.Parameter("@DateFrom", dtFrom.Value.ToString("yyyy-MM-dd")),
                           new Database.Parameter("@DateTo", dateTimeDateTo.Value.ToString("yyyy-MM-dd"))
                           );

                dataGridView1.DataSource = null;
                dataGridView1.DataSource = dsdsop.Tables[0];

                foreach (DataGridViewColumn col in this.dataGridView1.Columns)
                {
                    try
                    {
                        if (col.Name.ToLower().Contains("date"))
                        {
                            dataGridView1.Columns[col.Index].DefaultCellStyle.Format = mmCommonFunction.ERPDateSettings();
                        }
                        else
                        {
                            double result;
                            string v = Convert.ToString(dataGridView1[col.Index, 0].Value);
                            if (double.TryParse(v, out result))
                            {
                                dataGridView1.Columns[col.Index].DefaultCellStyle.Alignment = DataGridViewContentAlignment.BottomRight;
                            }
                        }
                    }
                    catch (Exception ex)
                    {

                    }
                }
                for (int i = 0; i < dataGridView1.Rows.Count - 1; i++)
                {
                    if (dataGridView1.Rows[i].Cells[2].Value.ToString() == "")
                    {
                        dataGridView1.Rows[i].DefaultCellStyle.Font = new Font(dataGridView1.Font, FontStyle.Bold);

                        dataGridView1.Rows[i].DefaultCellStyle.BackColor = System.Drawing.Color.GreenYellow;

                    }
                }
               
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString());
            }
        }

        private void checkBox2_CheckedChanged(object sender, EventArgs e)
        {
            try
            {
                if (checkBox2.Checked)
                {
                    for (int i = 0; i < comboCompanyName.Items.Count; i++)
                    {
                        comboCompanyName.SetItemChecked(i, true);
                    }
                }
                else
                {
                    for (int i = 0; i < comboCompanyName.Items.Count; i++)
                    {
                        comboCompanyName.SetItemChecked(i,false);
                    }

                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString());
            }
        }

        private void frmStockAnalysisReport_Load(object sender, EventArgs e)
        {

        }

        private void button4_Click(object sender, EventArgs e)
        {
            try
            {
                Database.OpenConnection(Utility.MaterialConnectionString);

                DataTable CompanyList = new DataTable("CompanyList");
                CompanyList.Columns.Add("StringValue");
                for (int j = 0; j < comboCompanyName.CheckedItems.Count; j++)
                {
                    CompanyList.Rows.Add(comboCompanyName.CheckedItems[j].ToString());
                }
                DataTable CompanyName = CompanyList;
                DataSet dsdsop = new DataSet();

                dsdsop = Database.GetDataSet("SP_Expense_EBIDTA ", CommandType.StoredProcedure,
                           new Database.Parameter("@companyname", CompanyName),
                           new Database.Parameter("@DateFrom", dtFrom.Value.ToString("yyyy-MM-dd")),
                           new Database.Parameter("@DateTo", dateTimeDateTo.Value.ToString("yyyy-MM-dd"))
                           );

                dataGridView1.DataSource = null;
                dataGridView1.DataSource = dsdsop.Tables[0];

                foreach (DataGridViewColumn col in this.dataGridView1.Columns)
                {
                    try
                    {
                        if (col.Name.ToLower().Contains("date"))
                        {
                            dataGridView1.Columns[col.Index].DefaultCellStyle.Format = mmCommonFunction.ERPDateSettings();
                        }
                        else
                        {
                            double result;
                            string v = Convert.ToString(dataGridView1[col.Index, 0].Value);
                            if (double.TryParse(v, out result))
                            {
                                dataGridView1.Columns[col.Index].DefaultCellStyle.Alignment = DataGridViewContentAlignment.BottomRight;
                            }
                        }
                    }
                    catch (Exception ex)
                    {

                    }
                }
                for (int i = 0; i < dataGridView1.Rows.Count - 1; i++)
                {
                    if (dataGridView1.Rows[i].Cells[2].Value.ToString() == "")
                    {
                        dataGridView1.Rows[i].DefaultCellStyle.Font = new Font(dataGridView1.Font, FontStyle.Bold);

                        dataGridView1.Rows[i].DefaultCellStyle.BackColor = System.Drawing.Color.GreenYellow;

                    }
                }

                dataGridView1.Columns[0].Width = 250;
                dataGridView1.Columns[2].Width = 300;


            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString());
            }
        }

        private void button5_Click(object sender, EventArgs e)
        {
            groupBox1.Visible = false;
        }

        private void label2_Click(object sender, EventArgs e)
        {

        }

        private void button6_Click(object sender, EventArgs e)
        {
            TabClass.OpenForm(new frmprovisionebidta());
        }

        private void button7_Click(object sender, EventArgs e)
        {
            try
            {
                if (dataGridView1.Rows.Count > 1)
                {
                    if (Database.OpenConnection(Utility.MaterialConnectionString))
                    {

                        Database.GetExecuteNonQueryCommand("delete from DiffStock");
                        for (int i = 0; i < dataGridView1.Rows.Count - 1; i++)
                        {
                            double stock = Convert.ToDouble(dataGridView1.Rows[i].Cells[25].Value)
                                 + Convert.ToDouble(dataGridView1.Rows[i].Cells[27].Value);

                            Database.GetExecuteNonQueryCommand("insert into DiffStock values('" +
                                dataGridView1.Rows[i].Cells[0].FormattedValue.ToString()
                                + "','" + dataGridView1.Rows[i].Cells[3].FormattedValue.ToString() + "'," + stock + ")");
                        }
                        groupBox2.Visible = true;
                        dataGridView3.Visible = true;
                        DataSet dsdsop = new DataSet();

                        dsdsop = Database.GetDataSet("select * from vw_DifferenceStock where companyname ='" + comboCompanyName.Text + "' and Diffstock !=0");

                        dataGridView3.DataSource = null;
                        dataGridView3.DataSource = dsdsop.Tables[0];

                        dataGridView3.RowsDefaultCellStyle.BackColor = System.Drawing.Color.LightBlue;
                        dataGridView3.AlternatingRowsDefaultCellStyle.BackColor = System.Drawing.Color.White;
                
                      //  dataGridView3.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
                
                        foreach (DataGridViewColumn col in this.dataGridView3.Columns)
                        {
                            try
                            {
                                double result;
                                string v = Convert.ToString(dataGridView3[col.Index, 0].Value);
                                if (double.TryParse(v, out result))
                                {
                                    dataGridView3.Columns[col.Index].DefaultCellStyle.Alignment = DataGridViewContentAlignment.BottomRight;
                                }

                            }
                            catch (Exception ex)
                            {

                            }
                        }

                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString());
            }
        }

        private void button8_Click(object sender, EventArgs e)
        {
            groupBox2.Visible = false;

        }

        private void button9_Click(object sender, EventArgs e)
        {
            try
            {
                Database.OpenConnection(Utility.MaterialConnectionString);

                DataTable CompanyList = new DataTable("CompanyList");
                CompanyList.Columns.Add("StringValue");
                for (int j = 0; j < comboCompanyName.CheckedItems.Count; j++)
                {
                    CompanyList.Rows.Add(comboCompanyName.CheckedItems[j].ToString());
                }
                DataTable CompanyName = CompanyList;
                DataSet dsdsop = new DataSet();

                dsdsop = Database.GetDataSet("SP_Expense_EBIDTA_NoCategory ", CommandType.StoredProcedure,
                           new Database.Parameter("@companyname", CompanyName),
                           new Database.Parameter("@DateFrom", dtFrom.Value.ToString("yyyy-MM-dd")),
                           new Database.Parameter("@DateTo", dateTimeDateTo.Value.ToString("yyyy-MM-dd"))
                           );

                dataGridView1.DataSource = null;
                dataGridView1.DataSource = dsdsop.Tables[0];

                foreach (DataGridViewColumn col in this.dataGridView1.Columns)
                {
                    try
                    {
                        if (col.Name.ToLower().Contains("date"))
                        {
                            dataGridView1.Columns[col.Index].DefaultCellStyle.Format = mmCommonFunction.ERPDateSettings();
                        }
                        else
                        {
                            double result;
                            string v = Convert.ToString(dataGridView1[col.Index, 0].Value);
                            if (double.TryParse(v, out result))
                            {
                                dataGridView1.Columns[col.Index].DefaultCellStyle.Alignment = DataGridViewContentAlignment.BottomRight;
                            }
                        }
                    }
                    catch (Exception ex)
                    {

                    }
                }
                for (int i = 0; i < dataGridView1.Rows.Count - 1; i++)
                {
                    if (dataGridView1.Rows[i].Cells[2].Value.ToString() == "")
                    {
                        dataGridView1.Rows[i].DefaultCellStyle.Font = new Font(dataGridView1.Font, FontStyle.Bold);

                        dataGridView1.Rows[i].DefaultCellStyle.BackColor = System.Drawing.Color.GreenYellow;

                    }
                }

                dataGridView1.Columns[0].Width = 250;
                dataGridView1.Columns[2].Width = 300;


            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString());
            }
        }

        private void button10_Click(object sender, EventArgs e)
        {
            if (FrmMain.UserName == "anil" || FrmMain.UserName == "erp" || FrmMain.UserName == "mani")
                TabClass.OpenForm(new frmStockJV());
            else
                MessageBox.Show("You don't have right to access Stock JV");
        }

        private void button11_Click(object sender, EventArgs e)
        {
            try
            {
                CloseBook();
                Database.OpenConnection(Utility.MaterialConnectionString);
                DataTable CompanyList = new DataTable("CompanyList");
                CompanyList.Columns.Add("StringValue");
                for (int j = 0; j < comboCompanyName.CheckedItems.Count; j++)
                    CompanyList.Rows.Add(comboCompanyName.CheckedItems[j].ToString());
                DataTable CompanyName = CompanyList;

                DataSet dsPurchase = Database.GetDataSet("SP_Purchase_EBIDTA_Pivot", CommandType.StoredProcedure,
                    new Database.Parameter("@companyname", CompanyName),
                    new Database.Parameter("@DateFrom", dtFrom.Value.ToString("yyyy-MM-dd")),
                    new Database.Parameter("@DateTo", dateTimeDateTo.Value.ToString("yyyy-MM-dd")));
                DataTable dtPurchase = dsPurchase.Tables[0].Copy();
                dtPurchase.Columns.Add("RecordType", typeof(string));
                foreach (DataRow r in dtPurchase.Rows)
                    r["RecordType"] = "Purchase";

                DataSet dsSales = Database.GetDataSet("SP_Sales_EBIDTA_Pivot", CommandType.StoredProcedure,
                    new Database.Parameter("@companyname", CompanyName),
                    new Database.Parameter("@DateFrom", dtFrom.Value.ToString("yyyy-MM-dd")),
                    new Database.Parameter("@DateTo", dateTimeDateTo.Value.ToString("yyyy-MM-dd")));
                DataTable dtSales = dsSales.Tables[0].Copy();
                dtSales.Columns.Add("RecordType", typeof(string));
                foreach (DataRow r in dtSales.Rows)
                    r["RecordType"] = "Sales";

                DataTable finalTable = dtPurchase.Clone();
                finalTable.Merge(dtPurchase);
                finalTable.Merge(dtSales);
                dataGridView1.DataSource = null;
                dataGridView1.DataSource = finalTable;

                foreach (DataGridViewColumn col in this.dataGridView1.Columns)
                {
                    try
                    {
                        if (col.Name.ToLower().Contains("date"))
                            dataGridView1.Columns[col.Index].DefaultCellStyle.Format = mmCommonFunction.ERPDateSettings();
                        else
                        {
                            double result;
                            string v = Convert.ToString(dataGridView1[col.Index, 0].Value);
                            if (double.TryParse(v, out result))
                            {
                                dataGridView1.Columns[col.Index].DefaultCellStyle.Alignment = DataGridViewContentAlignment.BottomRight;
                                dataGridView1.Columns[col.Index].DefaultCellStyle.Format = "N2";
                            }
                        }
                    }
                    catch (Exception)
                    {
                    }
                }

                for (int i = 0; i < dataGridView1.Rows.Count; i++)
                {
                    try
                    {
                        string type = Convert.ToString(dataGridView1.Rows[i].Cells["RecordType"].Value);
                        if (type == "HEADER_PURCHASE")
                        {
                            dataGridView1.Rows[i].DefaultCellStyle.BackColor = Color.SteelBlue;
                            dataGridView1.Rows[i].DefaultCellStyle.ForeColor = Color.White;
                            dataGridView1.Rows[i].DefaultCellStyle.Font = new Font(dataGridView1.Font, FontStyle.Bold);
                        }
                        else if (type == "HEADER_SALES")
                        {
                            dataGridView1.Rows[i].DefaultCellStyle.BackColor = Color.IndianRed;
                            dataGridView1.Rows[i].DefaultCellStyle.ForeColor = Color.White;
                            dataGridView1.Rows[i].DefaultCellStyle.Font = new Font(dataGridView1.Font, FontStyle.Bold);
                        }
                        else if (type == "Purchase")
                        {
                            dataGridView1.Rows[i].DefaultCellStyle.BackColor = Color.LightBlue;
                            dataGridView1.Rows[i].DefaultCellStyle.Font = new Font(dataGridView1.Font, FontStyle.Bold);
                        }
                        else if (type == "Sales")
                        {
                            dataGridView1.Rows[i].DefaultCellStyle.BackColor = Color.LightPink;
                            dataGridView1.Rows[i].DefaultCellStyle.Font = new Font(dataGridView1.Font, FontStyle.Bold);
                        }
                    }
                    catch (Exception)
                    {
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString());
            }
        }
    }
}
