// =============================================================================
// MRN-GODOWN COPY — do not compile next to original.
// Replace frmStoreInwardsWithoutPO.cs after review. Search tag: MRN-GODOWN
// Run StoreInwardsPayment_GodownName.sql on MaterialProcessing before this copy.
//
// RULE: the MRN screen asks for one godown, including Store Department.
// Store Department (and a blank GodownName on old MRNs) adds Item.StkInHand.
// Any other godown adds WareHouse.StkInHand for that item and does not touch Item.
// GodownName is saved on StoreInwardsPayment. Edit and delete use that same book.
// After save the godown is locked. Init starts a new MRN back on Store Department.
// ROLL-MATERIAL: when the godown is Roll Material Godown, boxes open on this screen.
// Loom 23 24 25 26 and needle loom 32 33 34 SMFOO161. + adds a box, v collapses it.
// Save writes the outside card and Prod_RMD_InOut. Update and delete do that only while the roll is still on Roll Material.
// The MRN line is the only warehouse add. Wastage / FIBC / Small Bag are not rewritten to a WIP item.
// The dropdown is labelMRNGodown and comboMRNGodown in the matching Designer file.
//
// LINE MAP (this copy), every MRN-GODOWN mark:
//   566    EnsureMRNGodownUi(); // MRN-GODOWN
//   1569   MessageBox.Show("Please select godown"); // MRN-GODOWN
//   1720   + TxtEwayNo.Text + "','" + dtpEway.Value.ToString("yyyy-MM-dd HH:mm") + "','" + MRNGodownSql() + "')"); // MRN-GODOWN
//   1791   double mrnDelta = Convert.ToDouble(dataGrid1[i, 6].ToString()); // MRN-GODOWN
//   1984   // MRN-GODOWN helper: one godown for the whole MRN.
//   2125   // MRN-GODOWN WHERE: former absolute Item.StkInHand write. WHY: godown gets only the difference, not the whole store bal
//   2172   ApplySavedMRNGodown(textStoreInwards.Text); // MRN-GODOWN
//   2357   ResetMRNGodownForNew(); // MRN-GODOWN
//   2673   PostMRNAbsolute(dataGrid1[i, 0].ToString(), StockInHand, DiffrenceRecdQty, LineGodownAt(i)); // MRN-GODOWN
//   2969   LoadMRNGodownList(); // MRN-GODOWN
//   3229   PostMRNAbsolute(dataGrid1[i, 0].ToString(), StockInHand, DiffrenceAcceptedQty, LineGodownAt(i)); // MRN-GODOWN
//   3777   PostMRNAbsolute(itemcode, StockInHand, DiffrenceAcceptedQty, SavedLineGodown(textStoreInwards.Text, itemcode)); // MRN-GODOWN
// =============================================================================
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Text;
using System.Windows.Forms;
using System.Collections;

namespace ERP
{
    public partial class frmStoreInwardsWithoutPO : Form
    {
        //AutoCompleteStringCollection DataItemName = new AutoCompleteStringCollection();

        bool IsDiff = false;
        bool IsAllCkeck = false;
        public static bool IsPurchaseRegister = false;
        public static string InwardNo = "";
        int TotalRows = 10;


        private DataSet ds = new DataSet("myDs");
        private DataTable dt = new DataTable("myDT");
        DataGridTableStyle dataGridStyle = new DataGridTableStyle();
        //System.Windows.Forms.ComboBox cboItemName = new System.Windows.Forms.ComboBox();

        DataTable dtitemlist = new DataTable();
        DataGridTextBoxColumn DtItemCode = new DataGridTextBoxColumn();//0
        DataGridTextBoxColumn DtItemDesc = new DataGridTextBoxColumn();//1
        DataGridTextBoxColumn DtUnit = new DataGridTextBoxColumn();//2
        DataGridTextBoxColumn DtChallanQty = new DataGridTextBoxColumn();//3
        DataGridTextBoxColumn DtRecdQty = new DataGridTextBoxColumn();//4
        DataGridTextBoxColumn DtAcceptedQty = new DataGridTextBoxColumn();//5

        DataGridTextBoxColumn DtRate = new DataGridTextBoxColumn();//06
        //DataGridTextBoxColumn DtDisPer = new DataGridTextBoxColumn();
        //DataGridTextBoxColumn DtExciseper = new DataGridTextBoxColumn();
        //DataGridTextBoxColumn DtVatPer = new DataGridTextBoxColumn();
        //DataGridTextBoxColumn DtDiscAmt = new DataGridTextBoxColumn();
        //DataGridTextBoxColumn DtExciseAmt = new DataGridTextBoxColumn();
        //DataGridTextBoxColumn DtVatAmt = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtAmount = new DataGridTextBoxColumn();//7
        DataGridTextBoxColumn DtPurpose = new DataGridTextBoxColumn();//8
        DataGridTextBoxColumn DtRemarks = new DataGridTextBoxColumn();//9
        DataGridTextBoxColumn DtQtypcs = new DataGridTextBoxColumn();//10
        DataGridTextBoxColumn DtCGSTPer = new DataGridTextBoxColumn();//11
        DataGridTextBoxColumn DtCGSTAmount = new DataGridTextBoxColumn();//12
        DataGridTextBoxColumn DtSGSTPer = new DataGridTextBoxColumn();//13
        DataGridTextBoxColumn DtSGSTAmount = new DataGridTextBoxColumn();//14
        DataGridTextBoxColumn DtIGSTPer = new DataGridTextBoxColumn();//15
        DataGridTextBoxColumn DtIGSTAmount = new DataGridTextBoxColumn();//16
        DataGridTextBoxColumn DtIndentSubCode = new DataGridTextBoxColumn();//17
        DataGridTextBoxColumn DtPONo = new DataGridTextBoxColumn();//18
        DataGridTextBoxColumn DtNetWt = new DataGridTextBoxColumn();//19
        DataGridTextBoxColumn DtHSNCode = new DataGridTextBoxColumn();//20

        DataGridTextBoxColumn DtLineGodown = new LineGodownColumn();
        ComboBox cboLineGodown = new ComboBox();
        bool lineGodownBusy;
        bool rollGridHooked;
        bool lineGodownHooked;

        ArrayList ArrItemCode = new ArrayList();
        string Prefix = "";
        int TotalItemCount = 0;
        bool IsClear = false;
        public frmStoreInwardsWithoutPO()
        {
            InitializeComponent();
            new ComboFilter(cboItemName);
            Tools.CallFunction.Form_Load(Form_Load, this.Name);
        }

        private void DesignTableStyle()
        {
            ds.Tables.Clear();
            dt.Columns.Clear();
            dataGrid1.TableStyles.Clear();

            dataGridStyle.AllowSorting = false;
            dataGridStyle.PreferredRowHeight = 24;
            dataGridStyle.MappingName = "myDT";
            dataGrid1.TableStyles.Add(dataGridStyle);

            dataGridStyle.GridColumnStyles.Add(DtItemCode);
            dataGridStyle.GridColumnStyles.Add(DtLineGodown);
            dataGridStyle.GridColumnStyles.Add(DtItemDesc);
            dataGridStyle.GridColumnStyles.Add(DtUnit);
            dataGridStyle.GridColumnStyles.Add(DtChallanQty);
            dataGridStyle.GridColumnStyles.Add(DtRecdQty);
            dataGridStyle.GridColumnStyles.Add(DtAcceptedQty);
            dataGridStyle.GridColumnStyles.Add(DtRate);
            //dataGridStyle.GridColumnStyles.Add(DtDisPer);
            //dataGridStyle.GridColumnStyles.Add(DtExciseper);
            //dataGridStyle.GridColumnStyles.Add(DtVatPer);
            //dataGridStyle.GridColumnStyles.Add(DtDiscAmt);
            //dataGridStyle.GridColumnStyles.Add(DtExciseAmt);
            //dataGridStyle.GridColumnStyles.Add(DtVatAmt);
            dataGridStyle.GridColumnStyles.Add(DtAmount);
            dataGridStyle.GridColumnStyles.Add(DtPurpose);
            dataGridStyle.GridColumnStyles.Add(DtRemarks);
            dataGridStyle.GridColumnStyles.Add(DtQtypcs);
            dataGridStyle.GridColumnStyles.Add(DtCGSTPer);
            dataGridStyle.GridColumnStyles.Add(DtCGSTAmount);
            dataGridStyle.GridColumnStyles.Add(DtSGSTPer);
            dataGridStyle.GridColumnStyles.Add(DtSGSTAmount);
            dataGridStyle.GridColumnStyles.Add(DtIGSTPer);
            dataGridStyle.GridColumnStyles.Add(DtIGSTAmount);
            dataGridStyle.GridColumnStyles.Add(DtIndentSubCode);
            dataGridStyle.GridColumnStyles.Add(DtPONo);
            dataGridStyle.GridColumnStyles.Add(DtNetWt);
            dataGridStyle.GridColumnStyles.Add(DtHSNCode);

            DtIndentSubCode.HeaderText = "Jobworkcode";
            DtIndentSubCode.MappingName = "PONo";
            DtIndentSubCode.Width = 0;
            //DtItemCode.ReadOnly = true;

            DtPONo.HeaderText = "JobSubCode";
            DtPONo.MappingName = "IndentSubCode";
            DtPONo.Width = 0;


            DtItemCode.HeaderText = "ItemCode";
            DtItemCode.MappingName = "ItemCode";
            DtItemCode.Width = 90;
            //DtItemCode.ReadOnly = true;

            DtItemDesc.HeaderText = "ItemDesc";
            DtItemDesc.MappingName = "ItemDesc";
            DtItemDesc.Width = 480;
            //DtItemDesc.ReadOnly = true;

            DtUnit.HeaderText = "Unit";
            DtUnit.MappingName = "Unit";
            DtUnit.Width = 100;
            //DtUnit.ReadOnly = true;


            DtChallanQty.HeaderText = "ChallanQty";
            DtChallanQty.MappingName = "ChallanQty";
            DtChallanQty.Width = 100;

            DtRecdQty.HeaderText = "RecdQty";
            DtRecdQty.MappingName = "RecdQty";
            DtRecdQty.Width = 100;

            DtAcceptedQty.HeaderText = "AcceptedQty";
            DtAcceptedQty.MappingName = "AcceptedQty";
            DtAcceptedQty.Width = 100;

            DtRate.HeaderText = "Rate";
            DtRate.MappingName = "Rate";
            DtRate.Width = 100;

            //DtDisPer.HeaderText = "Discount%";
            //DtDisPer.MappingName = "Discount%";
            //DtDisPer.Width = 60;

            //DtExciseper.HeaderText = "Excise%";
            //DtExciseper.MappingName = "Excise%";
            //DtExciseper.Width = 60;

            //DtVatPer.HeaderText = "Vat%";
            //DtVatPer.MappingName = "Vat%";
            //DtVatPer.Width = 60;

            //DtDiscAmt.HeaderText = "DiscAmt";
            //DtDiscAmt.MappingName = "DiscAmt";
            //DtDiscAmt.Width = 60;

            //DtExciseAmt.HeaderText = "ExciseAmt";
            //DtExciseAmt.MappingName = "ExciseAmt";
            //DtExciseAmt.Width = 60;

            //DtVatAmt.HeaderText = "VatAmt";
            //DtVatAmt.MappingName = "VatAmt";
            //DtVatAmt.Width = 60;

            DtAmount.HeaderText = "Amount";
            DtAmount.MappingName = "Amount";
            DtAmount.Width = 100;

            DtPurpose.HeaderText = "Purpose";
            DtPurpose.MappingName = "Purpose";
            DtPurpose.Width = 100;

            DtRemarks.HeaderText = "Remarks";
            DtRemarks.MappingName = "Remarks";
            DtRemarks.Width = 100;

            DtQtypcs.HeaderText = "Qtypcs";
            DtQtypcs.MappingName = "Qtypcs";
            DtQtypcs.Width = 100;

            DtCGSTPer.HeaderText = "CGSTper";
            DtCGSTPer.MappingName = "CGSTper";
            DtCGSTPer.Width = 50;

            DtCGSTAmount.HeaderText = "CGSTAmount";
            DtCGSTAmount.MappingName = "CGSTAmount";
            DtCGSTAmount.Width = 50;

            DtSGSTPer.HeaderText = "SGSTper";
            DtSGSTPer.MappingName = "SGSTper";
            DtSGSTPer.Width = 50;

            DtSGSTAmount.HeaderText = "SGSTAmount";
            DtSGSTAmount.MappingName = "SGSTAmount";
            DtSGSTAmount.Width = 50;

            DtIGSTPer.HeaderText = "IGSTper";
            DtIGSTPer.MappingName = "IGSTper";
            DtIGSTPer.Width = 50;

            DtIGSTAmount.HeaderText = "IGSTAmount";
            DtIGSTAmount.MappingName = "IGSTAmount";
            DtIGSTAmount.Width = 50;

            DtNetWt.HeaderText = "NetWT";
            DtNetWt.MappingName = "NetWT";
            DtNetWt.Width = 50;

            DtHSNCode.HeaderText = "HSNCODE";
            DtHSNCode.MappingName = "HSNCODE";
            DtHSNCode.Width = 50;
            DtHSNCode.ReadOnly = true;

            DtLineGodown.HeaderText = "Godown";
            DtLineGodown.MappingName = "LineGodown";
            DtLineGodown.Width = 200;
            cboLineGodown.DropDownStyle = ComboBoxStyle.DropDownList;
            if (!lineGodownHooked)
            {
                DtLineGodown.TextBox.Controls.Add(cboLineGodown);
                cboLineGodown.Dock = DockStyle.Fill;
                cboLineGodown.SelectedIndexChanged += new EventHandler(LineGodownPicked);
                DtLineGodown.TextBox.Enter += new EventHandler(LineGodownEnter);
                lineGodownHooked = true;
            }

            dataGrid1.AllowSorting = false;

            dataGrid1.CaptionText = "Item Information";
            dataGrid1.BackgroundColor = System.Drawing.Color.Lavender;
            // Set DataGrid Caption Background Color
            dataGrid1.CaptionBackColor = System.Drawing.Color.SlateBlue;
            // Set DataGrid Caption Foreground Color
            dataGrid1.CaptionForeColor = System.Drawing.Color.LemonChiffon;
            // Set DataGrid Parent Rows Background Color
            dataGrid1.ParentRowsBackColor = System.Drawing.Color.Lavender;
            // Set DataGrid Parent Rows Foreground Color
            dataGrid1.ParentRowsForeColor = System.Drawing.Color.SlateBlue;



            ds.Tables.Add(dt);
            DataColumn dc = new DataColumn("Itemcode", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("ItemDesc", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("Unit", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("ChallanQty", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("RecdQty", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("AcceptedQty", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("Rate", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);

            //dc = new DataColumn("Discount%", System.Type.GetType("System.String"));
            //dt.Columns.Add(dc);
            //dc = new DataColumn("Vat%", System.Type.GetType("System.String"));
            //dt.Columns.Add(dc);
            //dc = new DataColumn("Excise%", System.Type.GetType("System.String"));
            //dt.Columns.Add(dc);
            //dc = new DataColumn("DiscAmt", System.Type.GetType("System.String"));
            //dt.Columns.Add(dc);
            //dc = new DataColumn("ExciseAmt", System.Type.GetType("System.String"));
            //dt.Columns.Add(dc);
            //dc = new DataColumn("VatAmt", System.Type.GetType("System.String"));
            //dt.Columns.Add(dc);

            dc = new DataColumn("Amount", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("purpose", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("Remarks", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);

            dc = new DataColumn("Qtypcs", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);

            dc = new DataColumn("CGSTPer", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("CGSTAmount", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("SGSTPer", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("SGSTAmount", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("IGSTPer", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("IGSTAmount", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);

            dc = new DataColumn("IndentSubCode", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("PONO", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("NetWt", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("HSNCODE", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);

            dc = new DataColumn("LineGodown", System.Type.GetType("System.String"));
            dc.DefaultValue = MRNStoreBook;
            dt.Columns.Add(dc);

            DtChallanQty.TextBox.Leave += LeaveChalln;
            DtAcceptedQty.TextBox.Leave += (LeaveAcceted);


            DtChallanQty.TextBox.KeyPress += (Keypress);
            DtRate.TextBox.KeyPress += (Keypress);
            DtRecdQty.TextBox.KeyPress += (Keypress);

            //DtCGSTPer.TextBox.Leave += (LeaveAcceted);
            //DtSGSTPer.TextBox.Leave += (LeaveAcceted);
            //DtIGSTPer.TextBox.Leave += (LeaveAcceted);
            //DtSGSTAmount.TextBox.Leave += (LeaveAcceted);
            //DtCGSTAmount.TextBox.Leave += (LeaveAcceted);
            //DtIGSTAmount.TextBox.Leave += (LeaveAcceted);
        }
        private void Keypress(object sender, KeyPressEventArgs e)
        {

            try
            {
                // Verify that the pressed key isn't CTRL or any non-numeric digit
                if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar) && (e.KeyChar != '.'))
                {
                    e.Handled = true;
                }
                if (e.KeyChar == (char)Keys.Back)
                {
                    e.Handled = false;
                    return;
                }
                // If you want, you can allow decimal (float) numbers
                if (((sender as TextBox).Text.IndexOf('.') > -1))
                {
                    string strtext = (sender as TextBox).Text;
                    strtext = strtext.Substring(strtext.IndexOf('.') + 1);
                    if (strtext.Length > 2)
                        e.Handled = true;
                }

            }
            catch (Exception ex)
            {

            }

        }
        private void LeaveAcceted(object sender, System.EventArgs e)
        {
            try
            {
                if (!btnSave.Enabled) return;
                double dblcgstper = 0;
                double dblsgstper = 0;
                double dbligstper = 0;
                double dblcgstAmt = 0;
                double dblsgstAmt = 0;
                double dbligstAmt = 0;


                double rate = 0;
                double qty = 0;

                // rate = Math.Round(Utility.SafeConvertToDouble(ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["Rate"].ToString()), 3);
                ///
                /// ADD ERPRateDigit 
                /// 16-06-2020
                /// Change by nikhil
                ///
                rate = Math.Round(Utility.SafeConvertToDouble(ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["Rate"].ToString()), FrmMain.ERPRateDigit);
                ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["Rate"] = rate;

                //qty = Math.Round(Utility.SafeConvertToDouble(ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["AcceptedQty"].ToString()),3);
                ///
                /// ADD ERPQtyDigit 
                /// 16-06-2020
                /// Change by nikhil
                ///
                qty = Math.Round(Utility.SafeConvertToDouble(ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["AcceptedQty"].ToString()), FrmMain.ERPQtyDigit);
                ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["AcceptedQty"] = qty;
                dblcgstper = Utility.SafeConvertToDouble(ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["CGSTper"].ToString());
                dblsgstper = Utility.SafeConvertToDouble(ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["SGSTper"].ToString());
                dbligstper = Utility.SafeConvertToDouble(ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["IGSTper"].ToString());



                //dblcgstAmt = Math.Round((rate * qty) * dblcgstper / 100, 2);
                //dblsgstAmt = Math.Round((rate * qty) * dblsgstper / 100, 2);
                //dbligstAmt = Math.Round((rate * qty) * dbligstper / 100, 2);


                ///
                /// ADD ERPAmoutnDigit 
                /// 16-06-2020
                /// Change by nikhil
                ///



                dblcgstAmt = Math.Round((rate * qty) * dblcgstper / 100, FrmMain.ERPAmoutnDigit);
                dblsgstAmt = Math.Round((rate * qty) * dblsgstper / 100, FrmMain.ERPAmoutnDigit);
                dbligstAmt = Math.Round((rate * qty) * dbligstper / 100, FrmMain.ERPAmoutnDigit);

                ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["CGSTAmount"] = dblcgstAmt.ToString();
                ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["SGSTAmount"] = dblsgstAmt.ToString();
                ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["IGSTAmount"] = dbligstAmt.ToString();


            }
            catch (Exception ex)
            {
                MessageBox.Show("LeaveAcceted:" + ex.Message);
            }
        }
        private void LeaveChalln(object sender, System.EventArgs e)
        {
            try
            {
                if (!btnSave.Enabled) return;
                ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["RecdQty"] = ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["ChallanQty"].ToString();
                ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["AcceptedQty"] = ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["ChallanQty"].ToString();
            }
            catch (Exception ex)
            {
                MessageBox.Show("LeaveChallan:" + ex.Message);
            }
        }
        private void Form_Load()
        {
            new ComboFilter(comboPartyName);
            //new ComboFilter(cboItemName);

            comboInwardType.SelectedIndex = 0;
            comboInwardTypeAmt.SelectedIndex = 0;

            Cursor = Cursors.WaitCursor;
            lvTextFile.Visible = false;
            dateTimePicker1.CustomFormat = Tools.ToolsCommonFunction.ERPDateSettings();
            dateTimePicker1.Format = DateTimePickerFormat.Custom;
            dateTimeChallan.CustomFormat = Tools.ToolsCommonFunction.ERPDateSettings();
            dateTimeChallan.Format = DateTimePickerFormat.Custom;
            dateTimeForm.CustomFormat = Tools.ToolsCommonFunction.ERPDateSettings();
            dateTimeForm.Format = DateTimePickerFormat.Custom;
            dateTimeBill.CustomFormat = Tools.ToolsCommonFunction.ERPDateSettings();
            dateTimeBill.Format = DateTimePickerFormat.Custom;
            btnUpdate.Enabled = false;
            string strsql = "";
            if (Database.OpenConnection(Utility.MaterialConnectionString))
            {
                strsql = ("select name from factoryinfo");
                mmCommonFunction.Loadcombo(comboCompanyName, strsql, Utility.MaterialConnectionString);
                strsql = ("select firmname from vendor where isnull(IsClosed,0)=0 order by firmname");
                mmCommonFunction.Loadcombo(comboPartyName, strsql, Utility.MaterialConnectionString);
                strsql = ("select distinct(category) as category from categorymaster order by category");
                mmCommonFunction.Loadcombo(comboCategory, strsql, Utility.MaterialConnectionString);
                strsql = ("select distinct(transportname) as transportname from storeinwardspayment order by transportname");
                mmCommonFunction.Loadcombo(comboTransportName, strsql, Utility.MaterialConnectionString);
                strsql = ("select distinct(depttname) as depttname from ItemDeptt order by depttname");
                mmCommonFunction.Loadcombo(comboDeptt, strsql, Utility.MaterialConnectionString);
                Database.Closeconnection();
            }
            DesignTableStyle();
            //cboItemName.DropDownStyle = ComboBoxStyle.DropDownList;


            comboYear.Text = frmDefaultVale.Year;
            comboCompanyName.Text = frmDefaultVale.CompanyName;
            comboPartyName.SelectedIndex = 0;
            DataRow dr;
            for (int i = 0; i < TotalRows; i++)
            {
                dr = dt.NewRow();
                dr[0] = "";
                dr[1] = "";
                dr[2] = "";
                dr[3] = "";
                dr[4] = "";
                dr[5] = "";
                dr[6] = "";
                dr[7] = "";
                dr[8] = "";
                dr[9] = "";
                dr[10] = "";
                dr[11] = "";
                dr[12] = "";
                dr[13] = "";
                dr[14] = "";
                dr[15] = "";
                dr[16] = "";
                dr[17] = "";
                dr[18] = "";
                dr[19] = "";
                dr[20] = "";
                dt.Rows.Add(dr);
            }
            if (cboItemName.Items.Count == 0)
                GetItemDesc();

            DtItemDesc.TextBox.Controls.Add(cboItemName);
            cboItemName.Dock = DockStyle.Fill;
            cboItemName.Focus();
            //DtItemCode.TextBox.Controls.Add(cboItemCode);
            //cboItemName.Width = DtItemDesc.Width - 20;
            //cboItemCode.Width = DtItemCode.Width  ;
            dataGrid1.DataMember = "myDT";
            dataGrid1.DataSource = ds;
            cboItemName.FormattingEnabled = true;
            //cboItemName.SelectedIndexChanged += new EventHandler(cboSelectedIndexChanged);            
            //cboItemName.KeyUp += new KeyEventHandler(cboItemNameKeyUp);
            cboItemName.Leave += new EventHandler(cboSelectedIndexChanged);
            //cboItemName.KeyPress += new KeyPressEventArgs(cboItemNameKeyPress);

            if (Database.OpenConnection(Utility.DespacthConnectionString))
            {
                strsql = ("select advlicenseno from advlicense  where companyname = '" + comboCompanyName.Text + "' order by advlicenseno");
                mmCommonFunction.Loadcombo(comboAdvanceLicense, strsql, Utility.DespacthConnectionString);
            }
            if (Database.OpenConnection(Utility.MaterialConnectionString))
            {
                strsql = ("select Ledgername from ledgermaster where category = 'Expense' and companyname = '" + comboCompanyName.Text + "' order by Ledgername");
                mmCommonFunction.Loadcombo(comboExpenseHead, strsql, Utility.MaterialConnectionString);
            }
            if (comboExpenseHead.Items.Count > 0)
                comboExpenseHead.SelectedIndex = 0;

            if (IsPurchaseRegister)
            {
                textStoreInwards.Text = InwardNo;
                Readdata(true);
            }

            groupFormtoissue.Visible = false;
            DateTime dt2 = dateTimePicker1.Value;
            if (frmDefaultVale.Year != Utility.YRfromDate(dt2))
            {
                dateTimePicker1.Value = AccountCommonFunction.EndYearStart();
                comboYear.Text = frmDefaultVale.Year;
            }
            else
                comboYear.Text = frmDefaultVale.Year;

            EnsureMRNGodownUi(); // MRN-GODOWN
            Cursor = Cursors.Arrow;
        }

        private void UploadData()
        {

        }

        private void frmStoreInwardsWithoutPO_Load(object sender, EventArgs e)
        {
            Tools.CallFunction.Form_Load(Form_Load, this.Name);
        }

        private void cboSelectedIndexChanged(object sender, System.EventArgs e)
        {

            try
            {

                if (cboItemName.Text.Length > 0)
                {
                    DataTable dttemp = new DataTable();
                    string itemdesc = cboItemName.Text.Replace("'", "''");
                    dtitemlist.DefaultView.RowFilter = "ItemName='" + itemdesc + "'";
                    dttemp = dtitemlist.DefaultView.ToTable();
                    if (dttemp.Rows.Count == 1)
                    {
                        ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["ItemCode"] = dttemp.Rows[0]["Itemcode"].ToString();
                        ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["ItemDesc"] = dttemp.Rows[0]["ItemName"].ToString();
                        ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["Unit"] = dttemp.Rows[0]["unit"].ToString();
                        ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["hsncode"] = dttemp.Rows[0]["hsncode"].ToString();
                        Database.OpenConnection(Utility.MaterialConnectionString);
                        comboDeptt.Text = Convert.ToString(Database.GetExecuteNonQueryCommand_retrun("Select distinct deptt from itemcodes with(nolock) where itemcode='" +
                            dttemp.Rows[0]["Itemcode"].ToString() + "'"));
                    }
                    cboItemName.Text = "";
                }
                else
                {
                    cboItemName.Text = "";
                }

            }
            catch (Exception ex)
            {
                ex.Message.ToString();
            }
            //ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["ItemDesc"] = cboItemName.Text;
            //ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["ItemCode"] = GetItemCode();
            //ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["Unit"] = GetItemUnit();
        }

        private bool SetupListView(DataSet dataToShow)
        {
            try
            {
                return false;

                lvTextFile.Columns.Clear();
                lvTextFile.View = View.Details;
                lvTextFile.FullRowSelect = true;
                lvTextFile.GridLines = true;
                lvTextFile.MultiSelect = false;

                foreach (DataColumn textColumn in dataToShow.Tables[0].Columns)
                {
                    ColumnHeader header = new ColumnHeader();
                    header.Text = textColumn.Caption;
                    lvTextFile.Columns.Add(header);
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private bool ShowDataInListView(DataSet dataToShow, out string errorInfo)
        {
            errorInfo = String.Empty;
            try
            {
                lvTextFile.Items.Clear();
                foreach (DataRow textRow in dataToShow.Tables[0].Rows)
                {
                    ListViewItem li = new ListViewItem(textRow[0].ToString());
                    for (int i = 1; i < dataToShow.Tables[0].Columns.Count; i++)
                    {
                        li.SubItems.Add(textRow[i].ToString());
                    }
                    lvTextFile.Items.Add(li);
                }

                return true;
            }
            catch (Exception ex_show_data)
            {
                errorInfo = ex_show_data.Message;
                return false;
            }
        }





        private void cboItemNameKeyUp(object sender, KeyEventArgs e)
        {
            try
            {
                return;
                //lvTextFile.Clear();
                //string itemname = cboItemName.Text;
                //if (itemname.Contains("'"))
                //    itemname = itemname.Replace("'", "''");
                //if (Database.OpenConnection_Adapter(Utility.MaterialConnectionString))
                //{
                //    Database.myadapter = Database.GetAdapterCommand("select itemname from itemcodes with (nolock) where itemname like '%"
                //         + itemname + "%' and isfreeze = 'no' " +
                //         " and " + " (('" + dateTimePicker1.Value.ToString("yyyy-MM-dd")
                //        + "' BETWEEN FROMDATE AND TODATE) OR (FROMDATE <='" + dateTimePicker1.Value.ToString("yyyy-MM-dd") + "' AND TODATE IS NULL)) order by itemname "
                //    );
                //    DataSet dataset1 = new DataSet();
                //    Database.myadapter.Fill(dataset1, "itemcodes");
                //    SetupListView(dataset1);

                //    for (int i = 0; i < lvTextFile.Columns.Count; i++)
                //        lvTextFile.Columns[i].Width = 250;

                //    string errorInfo = String.Empty;
                //    //show data in list view:
                //    if (!ShowDataInListView(dataset1, out errorInfo))
                //    {
                //        MessageBox.Show("Failed to display text file (listview) :\n" + errorInfo,
                //            "Load Text File");
                //        return;
                //    }
                //}
                //lvTextFile.Visible = true;
            }
            catch (Exception ex)
            {
                ErrorMessageBox.Show(ex);
            }
        }

        private void cboitemname_leave(object sender, EventArgs e)
        {
            return;
            //string itemname = cboItemName.Text;
            //if (itemname.Contains("'"))
            //    itemname = itemname.Replace("'", "''");
            //if (Database.OpenConnection(Utility.MaterialConnectionString))
            //{
            //    Database.myreader = Database.GetExecuteReaderCommand("select * from itemcodes where itemname like '"
            //         + itemname + "%' and isfreeze = 'no' order by itemname");
            //    string ItemName = "";
            //    if (Database.myreader.Read())
            //        ItemName = Database.myreader["itemname"].ToString();
            //    Database.myreader.Close();
            //    cboItemName.Text = ItemName;
            //    Database.Closeconnection();
            //}
            //lvTextFile.Visible = false;
        }



        private void GetItemDesc()
        {
            cboItemName.Items.Clear();
            cboItemName.Text = "";

            //DataItemName = new AutoCompleteStringCollection();


            if (Database.OpenConnection(Utility.MaterialConnectionString))
            {
                string strsql = "select Itemcode,ItemName,unit,HSNCode from Item with (nolock) where companyname = '"
                        + comboCompanyName.Text + "' and isfreeze = 'no' and "
                        + " (('" + dateTimePicker1.Value.ToString("yyyy-MM-dd") + "' BETWEEN FROMDATE AND TODATE) OR (FROMDATE <='" + dateTimePicker1.Value.ToString("yyyy-MM-dd") + "' AND TODATE IS NULL))  "
                        + " order by itemname";

                DataTable dt = new DataTable();
                dt = Database.GetDataTable(strsql);
                DataView dataView = new DataView(dtitemlist);

                //cboItemName.DataSource = null;
                //cboItemName.DataSource = dataView;
                //cboItemName.DisplayMember = "ItemName";
                //cboItemName.ValueMember  = "Itemcode";

                for (int i = 0; i < dt.Rows.Count - 1; i++)
                {
                    cboItemName.Items.Add(dt.Rows[i][1].ToString());
                    //DataItemName.Add(dt.Rows[i][1].ToString());
                }
                //Database.myreader = Database.GetExecuteReaderCommand("select ItemName,Itemcode from Item with (nolock) where companyname = '"
                //        + comboCompanyName.Text + "' and isfreeze = 'no' order by itemname");
                //while (Database.myreader.Read())                
                //{
                //    //cboItemName.Items.Add(Database.myreader[0].ToString());
                //    DataItemName.Add(Database.myreader[0].ToString());
                //}
                //Database.myreader.Close();

                dtitemlist = new DataTable();
                dtitemlist = dt;// Database.GetDataTable("Select Itemcode,ItemName,unit from Item with (nolock) where companyname = '" + comboCompanyName.Text + "' and isfreeze = 'no' order by itemname");


                Database.Closeconnection();
                if (cboItemName.Items.Count > 0)
                    cboItemName.SelectedIndex = -1;
            }
            //cboItemName.AutoCompleteMode = AutoCompleteMode.Suggest;
            //cboItemName.AutoCompleteSource = AutoCompleteSource.CustomSource;
            //cboItemName.AutoCompleteCustomSource = DataItemName;

        }

        private string GetItemCode(string itemdesc = "")
        {
            string ItemCode = "";
            string itemname = "";
            if (itemdesc.Length > 0)
                itemname = itemdesc.ToString();
            else
                itemname = cboItemName.Text;

            if (itemname.Contains("'"))
                itemname = itemname.Replace("'", "''");
            if (Database.OpenConnection(Utility.MaterialConnectionString))
            {

                Database.myreader = Database.GetExecuteReaderCommand("select Itemcode from itemcodes with (nolock) where itemname = '"
                                             + itemname + "' and isfreeze = 'no'");
                if (Database.myreader.Read())
                    ItemCode = Database.myreader["ItemCode"].ToString();
                Database.myreader.Close();
                Database.Closeconnection();
            }
            return ItemCode;
        }

        private string GetItemUnit()
        {
            string ItemCode = "";
            string itemname = cboItemName.Text;
            if (itemname.Contains("'"))
                itemname = itemname.Replace("'", "''");
            if (Database.OpenConnection(Utility.MaterialConnectionString))
            {

                Database.myreader = Database.GetExecuteReaderCommand("select unit from item with (nolock) where itemname = '"
                                             + itemname + "' and isfreeze = 'no'");
                if (Database.myreader.Read())
                    ItemCode = Database.myreader["unit"].ToString();
                Database.myreader.Close();
                Database.Closeconnection();
            }
            return ItemCode;
        }

        private void DebitNote(string srno, int StoreInwardsIndex)
        {
            try
            {
                bool IsApplicableDebitNote = false;
                double totalBasic = 0;
                bool Isavail = true;
                string DebitNoteNumber = "";
                string IndentCode = "";

                if (btnUpdate.Enabled == true)
                {
                    for (int i = 0; i < ArrItemCode.Count; i++)
                    {
                        totalBasic += Convert.ToDouble(dataGrid1[i, 7].ToString());
                        if (Convert.ToDouble(dataGrid1[i, 5].ToString()) > Convert.ToDouble(dataGrid1[i, 6].ToString()))
                        {
                            IsApplicableDebitNote = true;
                            break;
                        }

                    }
                    if (IsApplicableDebitNote)
                    {
                        int VatPerc = 0;
                        int AddvatPerc = 0;
                        if (comboInwardTypeAmt.Text == "VAT")
                        {
                            int DiffVat = Convert.ToInt32(Convert.ToDouble(textBillAmount.Text) - Convert.ToDouble(textInwardVatAmt.Text)
                                - Convert.ToDouble(textInwardAddVatAmt.Text));
                            if (DiffVat > 0)
                            {
                                VatPerc = Convert.ToInt32((100 * Convert.ToDouble(textInwardVatAmt.Text)) / DiffVat);
                                AddvatPerc = Convert.ToInt32((100 * Convert.ToDouble(textInwardAddVatAmt.Text)) / DiffVat);
                            }
                        }
                        if (Database.OpenConnection(Utility.MaterialConnectionString))
                        {
                            Database.BeginTransaction();

                            int TotalDebitAmount = 0;
                            string TotalAMountinwords = "";
                            for (int i = 0; i < ArrItemCode.Count; i++)
                            {
                                if ((Convert.ToDouble(dataGrid1[i, 5].ToString()) > Convert.ToDouble(dataGrid1[i, 6].ToString())))
                                {
                                    int temp = Convert.ToInt32((Convert.ToDouble(dataGrid1[i, 5].ToString()) - Convert.ToDouble(dataGrid1[i, 6].ToString()))
                                          * Convert.ToDouble(dataGrid1[i, 7].ToString()));

                                    temp += Convert.ToInt32((temp * VatPerc) / 100);
                                    TotalDebitAmount += temp;

                                }
                            }

                            TotalDebitAmount += Convert.ToInt32(textInsuranceAmount.Text);
                            TotalDebitAmount += Convert.ToInt32(textDiscAmt.Text);
                            TotalDebitAmount += Convert.ToInt32(textDisc1Amt.Text);
                            TotalDebitAmount += Convert.ToInt32(textInsuranceAmount.Text);
                            TotalDebitAmount += Convert.ToInt32(textOtherCharge.Text);
                            TotalDebitAmount += Convert.ToInt32(textFrieght.Text);
                            TotalDebitAmount += Convert.ToInt32(textPkg.Text);
                            TotalDebitAmount += Convert.ToInt32(textSpDutyAmount.Text);
                            TotalAMountinwords = Utility.IntegerToWords(Convert.ToInt64(TotalDebitAmount));

                            int DebitNotesrno = 0;
                            bool IsDebitNote = false;
                            Database.myreader = Database.GetExecuteReaderCommand("select DebitNoteSrno,DebitNoteNumber from debitnote where srno = '"
                               + textStoreInwards.Text + "'");
                            if (Database.myreader.Read())
                            {
                                DebitNotesrno = Convert.ToInt32(Database.myreader[0].ToString());
                                DebitNoteNumber = Database.myreader[1].ToString();
                                IsDebitNote = true;
                            }
                            Database.myreader.Close();


                            Database.GetExecuteNonQueryCommand("delete from debitnote where srno = '" + srno + "'");
                            Database.GetExecuteNonQueryCommand("delete from debitnoteitem where srno = '" + srno + "'");

                            if (!IsDebitNote)
                            {

                                Database.myreader = Database.GetExecuteReaderCommand("select IndentCode from factoryinfo where name = '"
                                 + comboCompanyName.Text + "'");
                                if (Database.myreader.Read())
                                    IndentCode = Database.myreader[0].ToString();
                                Database.myreader.Close();

                                Database.myreader = Database.GetExecuteReaderCommand("select DebitNoteSrno,DebitNoteNumber from debitnote where companyname = '"
                                   + comboCompanyName.Text + "' and yr = '" + comboYear.Text + "' order by DebitNoteSrno desc");
                                if (Database.myreader.Read())
                                {
                                    DebitNotesrno = Convert.ToInt32(Database.myreader[0].ToString());
                                    DebitNoteNumber = Database.myreader[1].ToString();
                                }
                                Database.myreader.Close();
                                DebitNotesrno = DebitNotesrno + 1;
                                DebitNoteNumber = IndentCode + "/DB/" + comboYear.Text + "/" + DebitNotesrno.ToString();
                            }
                            Database.GetExecuteNonQueryCommand("insert into DebitNote values('"
                               + DebitNoteNumber + "'," + DebitNotesrno + ",'Qty Difference','"
                               + textStoreInwards.Text + "','No PO','" + comboPartyName.Text +
                               "','" + comboDeptt.Text + "','" + dateTimePicker1.Value.ToString("yyyy-MM-dd")
                               + "','" + textDorOfBill.Text + "','" + textVehicalNo.Text
                               + "','" + textBillNo.Text + "','" + comboTransportName.Text
                               + "','" + textLRNoDate.Text + "','" + textChallanNo.Text
                               + "','" + textMRNo.Text + "','" + textOther.Text
                               + "','" + textRemarks.Text + "','" + comboCompanyName.Text
                               + "','" + FrmMain.UserName + "','" + comboYear.Text
                               + "','" + dateTimeChallan.Value.ToString("yyyy-MM-dd") + "'," + textFrieght.Text
                               + "," + textPkg.Text + "," + textOtherCharge.Text
                               + "," + textBillAmount.Text + ",'" + comboPartyName.Text
                               + "'," + textInwardExcisePer.Text + "," + textInwardEduCessPer.Text
                               + "," + textInwardHiEduPer.Text + "," + VatPerc
                               + "," + AddvatPerc + "," + textInwardExciseAmt.Text
                               + "," + textInwardEduCessAmt.Text + "," + textInwardHiEduAmt.Text
                               + "," + textInwardVatAmt.Text + "," + textInwardAddVatAmt.Text
                               + ",'" + comboInwardType.Text + "','" + comboReportType.Text
                               + "'," + textDiscAmt.Text + "," + textDisc1Amt.Text
                               + "," + textInsuranceAmount.Text + ",'" + textSpDutyName.Text
                               + "'," + textSpDutyAmount.Text + ",'No PO','" + "','" + textNote.Text
                               + "','" + textBatchNo.Text + "','','',''," + TotalDebitAmount
                               + ",'" + TotalAMountinwords + "','','')");


                            double TotalRates = 0;
                            ArrayList ArrTotalRate = new ArrayList();
                            for (int k = 0; k < ArrItemCode.Count; k++)
                            {
                                if (dataGrid1[k, 2].ToString() != "" || dataGrid1[k, 4].ToString() != ""
                                    || dataGrid1[k, 5].ToString() != "" || dataGrid1[k, 2].ToString() != "")
                                {
                                    for (int j = 4; j <= 8; j++)
                                    {
                                        if (dataGrid1[k, j].ToString() == "")
                                            dataGrid1[k, j] = "0";
                                        Convert.ToDouble(dataGrid1[k, j].ToString());

                                    }
                                    TotalRates += Convert.ToDouble(dataGrid1[k, 8].ToString());
                                    ArrTotalRate.Add(dataGrid1[k, 8].ToString());
                                }
                            }

                            if (TotalRates == 0)
                                TotalRates = 1;

                            for (int i = 0; i < ArrItemCode.Count; i++)
                            {
                                if ((Convert.ToDouble(dataGrid1[i, 5].ToString()) > Convert.ToDouble(dataGrid1[i, 6].ToString())))
                                {

                                    ArrayList ArrDiscAmt = new ArrayList();
                                    double Amount = 0;
                                    if (dataGrid1[i, 6].ToString() == "0")
                                        Amount = 0;
                                    else
                                        Amount = ((Convert.ToDouble(textBillAmount.Text) * Convert.ToDouble(ArrTotalRate[i].ToString()))
                                                                                            / (TotalRates * Convert.ToDouble(dataGrid1[i, 6].ToString())));

                                    string ItemName = dataGrid1[i, 2].ToString();
                                    if (ItemName.Contains("'"))
                                        ItemName = ItemName.Replace("'", "''");

                                    Isavail = Database.GetExecuteNonQueryCommand("insert into debitnoteitem values('"
                                        + DebitNoteNumber + "'," + DebitNotesrno + ",'" + textStoreInwards.Text + "','No PO','" + dateTimePicker1.Value.ToString("yyyy-MM-dd") + "','"
                                        + ItemName + "','" + dataGrid1[i, 0].ToString() + "',"
                                        + dataGrid1[i, 4].ToString() + "," + dataGrid1[i, 5].ToString()
                                        + ",'" + dataGrid1[i, 3].ToString() + "','',0,0," + StoreInwardsIndex
                                        + ",'No Subcode'," + dataGrid1[i, 7].ToString() + "," + Amount
                                        + ",'" + FrmMain.UserName + "'," + dataGrid1[i, 5].ToString()
                                        + ",0,0,0,0,0,0,'" + dataGrid1[i, 10].ToString() + "','"
                                        + dataGrid1[i, 9].ToString() + "'," + dataGrid1[i, 6].ToString()
                                        + ",'" + comboCompanyName.Text + "'," + dataGrid1[i, 8].ToString()
                                        + ",0,0," + (Convert.ToDouble(dataGrid1[i, 5].ToString()) - Convert.ToDouble(dataGrid1[i, 6].ToString()))
                                        + "," + (Convert.ToDouble(dataGrid1[i, 5].ToString()) - Convert.ToDouble(dataGrid1[i, 6].ToString())) *
                                        Convert.ToDouble(dataGrid1[i, 7].ToString()) + ")");
                                }
                            }
                            Database.CommitTransaction();
                            MessageBox.Show("Debit Note " + DebitNoteNumber + " is saved successfully");

                        }
                    }
                }
                else
                {
                    for (int i = 0; i < TotalRows; i++)
                    {
                        if (dataGrid1[i, 7].ToString() != "")
                        {
                            totalBasic += Convert.ToDouble(dataGrid1[i, 7].ToString());
                            if (Convert.ToDouble(dataGrid1[i, 5].ToString()) > Convert.ToDouble(dataGrid1[i, 6].ToString()))
                            {
                                IsApplicableDebitNote = true;
                                break;
                            }
                        }

                    }
                    if (IsApplicableDebitNote)
                    {

                        int VatPerc = 0;
                        int AddvatPerc = 0;
                        if (comboInwardTypeAmt.Text == "VAT")
                        {

                            int DiffVat = Convert.ToInt32(Convert.ToDouble(textBillAmount.Text) - Convert.ToDouble(textInwardVatAmt.Text)
                                 - Convert.ToDouble(textInwardAddVatAmt.Text));

                            if (DiffVat > 0)
                            {
                                VatPerc = Convert.ToInt32((100 * Convert.ToDouble(textInwardVatAmt.Text)) / DiffVat);
                                AddvatPerc = Convert.ToInt32((100 * Convert.ToDouble(textInwardAddVatAmt.Text)) / DiffVat);
                            }
                        }

                        if (Database.OpenConnection(Utility.MaterialConnectionString))
                        {
                            Database.BeginTransaction();

                            int DebitNotesrno = 0;

                            int TotalDebitAmount = 0;
                            string TotalAMountinwords = "";
                            for (int i = 0; i < TotalRows; i++)
                            {
                                if (dataGrid1[i, 5].ToString() != "")
                                {
                                    if ((Convert.ToDouble(dataGrid1[i, 5].ToString()) > Convert.ToDouble(dataGrid1[i, 6].ToString())))
                                    {
                                        int temp = Convert.ToInt32((Convert.ToDouble(dataGrid1[i, 5].ToString()) - Convert.ToDouble(dataGrid1[i, 6].ToString()))
                                              * Convert.ToDouble(dataGrid1[i, 7].ToString()));

                                        temp += Convert.ToInt32((temp * VatPerc) / 100);
                                        TotalDebitAmount += temp;

                                    }
                                }
                            }

                            TotalDebitAmount += Convert.ToInt32(textInsuranceAmount.Text);
                            TotalDebitAmount += Convert.ToInt32(textDiscAmt.Text);
                            TotalDebitAmount += Convert.ToInt32(textDisc1Amt.Text);
                            TotalDebitAmount += Convert.ToInt32(textInsuranceAmount.Text);
                            TotalDebitAmount += Convert.ToInt32(textOtherCharge.Text);
                            TotalDebitAmount += Convert.ToInt32(textFrieght.Text);
                            TotalDebitAmount += Convert.ToInt32(textPkg.Text);
                            TotalDebitAmount += Convert.ToInt32(textSpDutyAmount.Text);
                            TotalAMountinwords = Utility.IntegerToWords(Convert.ToInt64(TotalDebitAmount));

                            Database.GetExecuteNonQueryCommand("delete from debitnote where srno = '" + srno + "'");
                            Database.GetExecuteNonQueryCommand("delete from debitnoteitem where srno = '" + srno + "'");

                            Database.myreader = Database.GetExecuteReaderCommand("select IndentCode from factoryinfo where name = '"
                               + comboCompanyName.Text + "'");
                            if (Database.myreader.Read())
                                IndentCode = Database.myreader[0].ToString();
                            Database.myreader.Close();

                            Database.myreader = Database.GetExecuteReaderCommand("select DebitNoteSrno,DebitNoteNumber from debitnote where companyname = '"
                               + comboCompanyName.Text + "' and yr = '" + comboYear.Text + "' order by DebitNoteSrno desc");
                            if (Database.myreader.Read())
                            {
                                DebitNotesrno = Convert.ToInt32(Database.myreader[0].ToString());
                                DebitNoteNumber = Database.myreader[1].ToString();
                            }
                            Database.myreader.Close();
                            DebitNotesrno = DebitNotesrno + 1;
                            DebitNoteNumber = IndentCode + "/DB/" + comboYear.Text + "/" + DebitNotesrno.ToString();
                            Database.GetExecuteNonQueryCommand("insert into DebitNote values('"
                               + DebitNoteNumber + "'," + DebitNotesrno + ",'Qty Difference','"
                               + srno + "','No PO','" + comboPartyName.Text +
                               "','" + comboDeptt.Text + "','" + dateTimePicker1.Value.ToString("yyyy-MM-dd")
                               + "','" + textDorOfBill.Text + "','" + textVehicalNo.Text
                               + "','" + textBillNo.Text + "','" + comboTransportName.Text
                               + "','" + textLRNoDate.Text + "','" + textChallanNo.Text
                               + "','" + textMRNo.Text + "','" + textOther.Text
                               + "','" + textRemarks.Text + "','" + comboCompanyName.Text
                               + "','" + FrmMain.UserName + "','" + comboYear.Text
                               + "','" + dateTimeChallan.Value.ToString("yyyy-MM-dd") + "'," + textFrieght.Text
                               + "," + textPkg.Text + "," + textOtherCharge.Text
                               + "," + textBillAmount.Text + ",'" + comboPartyName.Text
                               + "'," + textInwardExcisePer.Text + "," + textInwardEduCessPer.Text
                               + "," + textInwardHiEduPer.Text + "," + VatPerc
                               + "," + AddvatPerc + "," + textInwardExciseAmt.Text
                               + "," + textInwardEduCessAmt.Text + "," + textInwardHiEduAmt.Text
                               + "," + textInwardVatAmt.Text + "," + textInwardAddVatAmt.Text
                               + ",'" + comboInwardType.Text + "','" + comboReportType.Text
                               + "'," + textDiscAmt.Text + "," + textDisc1Amt.Text
                               + "," + textInsuranceAmount.Text + ",'" + textSpDutyName.Text
                               + "'," + textSpDutyAmount.Text + ",'No PO'"
                               + ",'" + "','" + textNote.Text
                               + "','" + textBatchNo.Text + "','','',''," + TotalDebitAmount
                               + ",'" + TotalAMountinwords + "','','')");

                            double TotalRates = 0;
                            ArrayList ArrTotalRate = new ArrayList();
                            for (int k = 0; k < TotalRows; k++)
                            {
                                if (dataGrid1[k, 2].ToString() != "" || dataGrid1[k, 4].ToString() != ""
                                    || dataGrid1[k, 5].ToString() != "" || dataGrid1[k, 2].ToString() != "")
                                {
                                    for (int j = 4; j <= 8; j++)
                                    {
                                        if (dataGrid1[k, j].ToString() == "")
                                            dataGrid1[k, j] = "0";
                                        Convert.ToDouble(dataGrid1[k, j].ToString());

                                    }
                                    TotalRates += Convert.ToDouble(dataGrid1[k, 8].ToString());
                                    ArrTotalRate.Add(dataGrid1[k, 8].ToString());

                                }
                            }

                            if (TotalRates == 0)
                                TotalRates = 1;


                            for (int i = 0; i < TotalRows; i++)
                            {
                                if (dataGrid1[i, 5].ToString() != "")
                                {
                                    if ((Convert.ToDouble(dataGrid1[i, 5].ToString()) > Convert.ToDouble(dataGrid1[i, 6].ToString())))
                                    {

                                        string ItemName = dataGrid1[i, 2].ToString();
                                        if (ItemName.Contains("'"))
                                            ItemName = ItemName.Replace("'", "''");

                                        double Amount = ((Convert.ToDouble(textBillAmount.Text) * Convert.ToDouble(ArrTotalRate[i].ToString()))
                                                                                   / (TotalRates * Convert.ToDouble(dataGrid1[i, 6].ToString())));

                                        Isavail = Database.GetExecuteNonQueryCommand("insert into debitnoteitem values('"
                                           + DebitNoteNumber + "'," + DebitNotesrno + ",'" + srno + "','No PO','" + dateTimePicker1.Value.ToString("yyyy-MM-dd") + "','"
                                           + ItemName + "','" + dataGrid1[i, 0].ToString() + "',"
                                           + dataGrid1[i, 4].ToString() + "," + dataGrid1[i, 5].ToString()
                                           + ",'" + dataGrid1[i, 3].ToString() + "','',0,0," + StoreInwardsIndex
                                           + ",'No Subcode'," + dataGrid1[i, 7].ToString() + "," + Amount
                                           + ",'" + FrmMain.UserName + "'," + dataGrid1[i, 5].ToString()
                                           + ",0,0,0,0,0,0,'" + dataGrid1[i, 10].ToString() + "','"
                                           + dataGrid1[i, 9].ToString() + "'," + dataGrid1[i, 6].ToString()
                                           + ",'" + comboCompanyName.Text + "'," + dataGrid1[i, 8].ToString()
                                           + ",0,0," + (Convert.ToDouble(dataGrid1[i, 5].ToString()) - Convert.ToDouble(dataGrid1[i, 6].ToString()))
                                           + "," + (Convert.ToDouble(dataGrid1[i, 5].ToString()) - Convert.ToDouble(dataGrid1[i, 6].ToString())) *
                                           Convert.ToDouble(dataGrid1[i, 7].ToString()) + ")");

                                    }
                                }
                            }
                            Database.CommitTransaction();
                        }
                        if (Isavail)
                            MessageBox.Show("Debit Note No " + DebitNoteNumber + " is saved successfully");

                    }

                }
            }
            catch (Exception ex)
            {
                Database.RollBackTransaction();
                ErrorMessageBox.Show(ex);
            }
        }

        private string GenerateMRNNo(string category, string subcategory, string companyname,
           ref int categoryseriesno, ref string series)
        {
            string MRNo = "";

            Database.myreader = Database.GetExecuteReaderCommand("Select series from categorymaster  where category = '"
             + comboCategory.Text + "' and subcategory = '" + comboSubCategory.Text + "'");
            if (Database.myreader.Read())
                series = Database.myreader[0].ToString();
            Database.myreader.Close();
            if (series.Length == 0)
            {
                MRNo = "";
                return MRNo;

            }
            Database.myreader = Database.GetExecuteReaderCommand("Select categoryseriesno from storeinwardspayment where category = '"
             + comboCategory.Text + "' and subcategory = '" + comboSubCategory.Text + "' and companyname = '"
             + comboCompanyName.Text + "' and yr = '" + comboYear.Text + "' order by sysdate DESC,categoryseriesno desc");
            if (Database.myreader.Read())
                categoryseriesno = Convert.ToInt32(Database.myreader[0].ToString());
            Database.myreader.Close();

            categoryseriesno = categoryseriesno + 1;
            MRNo = series + " " + categoryseriesno.ToString();

            return MRNo;
        }

        private bool MatchAmountAgainstBillAmount(ref double DiffAmount)
        {
            double TotalAmount = 0;
            double BillAmount = Convert.ToDouble(textBillAmount.Text);
            for (int i = 0; i < TotalRows; i++)
            {
                if (dataGrid1[i, 2].ToString() != "" || dataGrid1[i, 4].ToString() != ""
                    || dataGrid1[i, 5].ToString() != "" || dataGrid1[i, 2].ToString() != "")
                {
                    TotalAmount += Convert.ToDouble(dataGrid1[i, 6].ToString())
                        * Convert.ToDouble(dataGrid1[i, 7].ToString());
                }
            }
            TotalAmount += Convert.ToDouble(textFrieght.Text);
            TotalAmount += Convert.ToDouble(textPkg.Text);
            TotalAmount += Convert.ToDouble(textOtherCharge.Text);
            TotalAmount += Convert.ToDouble(textInwardExciseAmt.Text);
            TotalAmount += Convert.ToDouble(textInwardEduCessAmt.Text);
            TotalAmount += Convert.ToDouble(textInwardHiEduAmt.Text);
            TotalAmount += Convert.ToDouble(textInwardVatAmt.Text);
            TotalAmount += Convert.ToDouble(textInwardAddVatAmt.Text);
            TotalAmount += Convert.ToDouble(textInsuranceAmount.Text);
            TotalAmount += Convert.ToDouble(textSpDutyAmount.Text);
            TotalAmount -= Convert.ToDouble(textDiscAmt.Text);
            TotalAmount -= Convert.ToDouble(textDisc1Amt.Text);

            if (TotalAmount == BillAmount)
                return true;
            else
            {
                DiffAmount = BillAmount - TotalAmount;
                return false;
            }

        }
        private bool CheckItemCodeAgainstItemName()
        {
            bool Validate = true;
            Database.OpenConnection(Utility.MaterialConnectionString);
            for (int i = 0; i < TotalRows; i++)
            {
                if (dataGrid1[i, 2].ToString() != "")
                {
                    string itemcode = "";
                    string itemname = dataGrid1[i, 2].ToString();
                    if (itemname.Contains("'"))
                        itemname = itemname.Replace("'", "''");

                    Database.myreader = Database.GetExecuteReaderCommand("select Distinct(itemcode) from item with (nolock) where itemname = '"
                        + itemname + "' and isfreeze = 'no' and " +
                        "(('" + dateTimePicker1.Value.ToString("yyyy-MM-dd") + "' BETWEEN FROMDATE AND TODATE) OR (FROMDATE <='" + dateTimePicker1.Value.ToString("yyyy-MM-dd") + "' AND TODATE IS NULL)) ");
                    if (Database.myreader.Read())
                        itemcode = Database.myreader["itemcode"].ToString();
                    Database.myreader.Close();

                    //itemname = itemname.Replace("'", "''");
                    if (dataGrid1[i, 0].ToString().Trim() != itemcode.Trim() || itemcode == "")
                    {
                        Validate = false;
                        return false;
                    }
                }
            }
            return Validate;
        }

        private bool IsNumeric(string chkNumeric)
        {
            double intOutVal;
            bool isValidNumeric = false;
            isValidNumeric = double.TryParse(chkNumeric, out intOutVal);
            return isValidNumeric;
        }

        private string GridNum(int row, int col)
        {
            string text = "";
            try
            {
                object cell = dataGrid1[row, col];
                if (cell != null)
                    text = cell.ToString().Trim();
            }
            catch (Exception)
            {
                text = "";
            }
            if (text.Length == 0)
                return "0";
            return text;
        }

        private string GridText(int row, int col)
        {
            string text = "";
            try
            {
                object cell = dataGrid1[row, col];
                if (cell != null)
                    text = cell.ToString().Trim();
            }
            catch (Exception)
            {
                text = "";
            }
            return text.Replace("'", "''");
        }
        private void btnSave_Click(object sender, EventArgs e)
        {
            ArmRollPass("save");
            bool blntran = false;
            #region Check yr
            if (Database.OpenConnection(Utility.MaterialConnectionString))
            {
                int intRec = Convert.ToInt32(Database.GetExecuteNonQueryCommand_retrun("Select Count(*) from yearMaster where yr='" + comboYear.Text + "'"));
                if (intRec == 0)
                {
                    comboYear.Text = "";
                    comboYear.Text = frmDefaultVale.Year;
                    MessageBox.Show("Please Check Year");
                    return;
                }
            }
            #endregion
            #region Check for HSnCode
            for (int i = 0; i < TotalRows; i++)
            {
                if (dataGrid1[i, 0].ToString() != "")
                {
                    #region check with HSN and Netwt 27.09.2021
                    using (System.Data.SqlClient.SqlConnection con = new System.Data.SqlClient.SqlConnection(Utility.MaterialConnectionString))
                    {
                        con.Open();
                        string str = "select isNull(hsncode,''),deptt from item where itemcode = '" +
                       dataGrid1[i, 3].ToString() + "' and companyname ='" + comboCompanyName.Text + "'";

                        System.Data.SqlClient.SqlCommand command = new System.Data.SqlClient.SqlCommand(str, con);
                        System.Data.SqlClient.SqlDataReader reader = command.ExecuteReader();
                        if (reader.Read())
                        {
                            string st = Convert.ToString(reader[0]);
                            double Netwt = Utility.SafeConvertToDouble(dataGrid1[i, 20]);

                            if (st.Length == 0)
                            {
                                MessageBox.Show("Please mention HSN Code in Item :-" + dataGrid1[i, 2].ToString());
                                return;
                            }
                            if (st != dataGrid1[i, 21].ToString())
                            {
                                ds.Tables["myDT"].Rows[i]["hsncode"] = st;
                            }
                            if (Netwt == 0)
                            {
                                string deptt = Convert.ToString(reader[1]).ToLower();
                                if (deptt == "rm" || deptt == "SF" || deptt == "FG" || deptt == "RM Consumables")
                                {
                                    MessageBox.Show("Please Enter Netwt for Selected Item");
                                    return;
                                }

                            }
                        }
                    }
                    #endregion

                    //string st = Convert.ToString(Database.GetExecuteNonQueryCommand_retrun("select isNull(hsncode,'') from item where itemcode = '" +
                    //    dataGrid1[i, 0].ToString() + "' and companyname ='" + comboCompanyName.Text + "'"));
                    //if (st.Length == 0)
                    //{
                    //    MessageBox.Show("Please mention HSN Code in Item :-" + dataGrid1[i, 2].ToString());
                    //    return;
                    //}
                    //else
                    //{
                    //    if (st != dataGrid1[i, 21].ToString())
                    //    {
                    //        ds.Tables["myDT"].Rows[i]["hsncode"] = st;
                    //    }
                    //}
                }
            }
            #endregion
            #region Bill date lock as per Voucher Type Lock In Accounts.14.09.2020 Remove check as required to allow entry in Bill Date
            //if (!Utility.CheckAccountVoucherDateFreeze(dateTimeBill.Value, comboCompanyName.Text, "Purchase"))
            //{
            //    MessageBox.Show("This Bill date freezed");
            //    dateTimeBill.Focus();
            //    return;
            //}
            #endregion
            #region check JobIn for Self 02.Sep.2020
            if (comboSubCategory.Text.ToLower() == "self")
            {
                if (checkedListBox1.CheckedItems.Count == 0)
                {
                    MessageBox.Show("Please Select Challan No against Job Inwards.\nClick on Load JW button to load all Jobwork Challan for Selected Vendor");
                    return;
                }
            }
            #endregion
            #region check for Inward Qty and Challan Qty 13.Jan.2022
            if (comboSubCategory.Text.ToLower() == "self")
            {
                for (int i = 0; i < checkedListBox1.CheckedItems.Count; i++)
                {
                    string challanno = checkedListBox1.CheckedItems[i].ToString();
                    if (Database.OpenConnection(Utility.DespacthConnectionString))
                    {

                    }
                }
            }
            #endregion
            if (comboPartyName.Text.Length == 0 || comboPartyName.Text.Trim() == "")
            {
                MessageBox.Show("Please Select Vendor Name");
                return;
            }
            if (comboSubCategory.Text.ToLower() == "self" && comboCategory.Text.ToLower() == "job in")
            {
                if (checkedListBox1.CheckedItems.Count == 0)
                {
                    MessageBox.Show("Please Select Jobwork Ann./ Challan 5A ");
                    return;
                }
            }
            #region 21.08.2020
            if (Database.OpenConnection(Utility.MaterialConnectionString))
            {
                if (txt_G_Inw_No.Text.Length == 0)
                {
                    MessageBox.Show("Please Enter Gate Inward No ");
                    return;
                }
                int rec = Convert.ToInt32(Database.GetExecuteNonQueryCommand_retrun("Select Count(*) from StoreInwardsPayment where Gate_Inward_No='" + txt_G_Inw_No.Text
                    + "' and CompanyName='" + comboCompanyName.Text + "' and sysdate between '" + AccountCommonFunction.StartYear(comboYear.Text, "Fromdate").ToString("yyyy-MM-dd")
                    + "' and Getdate()"));
                if (rec > 0)
                {
                    MessageBox.Show("Gate Inward No is already enterd for current financial year.");
                    return;
                }
            }
            #endregion
            if (!mmCommonFunction.IsMSMEValidate(comboPartyName.Text))
            {
                MessageBox.Show("Please Update MSME Option in Vendor Master");
                return;
            }
            int VenCnt = mmCommonFunction.VendorLedgerName(comboPartyName.Text, comboCompanyName.Text, dateTimePicker1.Value);
            if (VenCnt == 0)
            {
                MessageBox.Show("No Account Ledger Found for this Vendor.\nPlease Ask Account Dept to create Ledger for this Vendor");
                return;
            }
            if (textBillNo.Text.Length == 0)
            {
                MessageBox.Show("Pl fill proper bill no");
                return;
            }
            if (textChallanNo.Text.Length == 0)
            {
                MessageBox.Show("Pl fill proper Challan no");
                return;
            }
            #region 14.09.2020 Remove check as required to allow entry in Bill Date
            //if (dateTimeBill.Value >= dateTimePicker1.Value.AddDays(30) || dateTimeBill.Value <= dateTimePicker1.Value.AddDays(-30))
            //{
            //    MessageBox.Show("Pl fill proper bill date");
            //    return;
            //}
            #endregion
            if (dateTimeChallan.Value >= dateTimePicker1.Value.AddDays(30) || dateTimeChallan.Value <= dateTimePicker1.Value.AddDays(-30))
            {
                MessageBox.Show("Pl fill proper Challan date");
                return;
            }
            else if (TxtEwayNo.Text.Length == 0) //&& Utility.SafeConvertToDouble(textBillAmount.Text) >= 50000 && dateTimePicker1.Value >= Convert.ToDateTime("2018-02-01 00:00:00"))
            {
                MessageBox.Show("Please Enter E-Way No");
                return;
            }
            else if (IsNumeric(textRoundOff.Text) == false)
                MessageBox.Show("Please enter  proper round off value");
            else
            {
                if (comboPartyName.Items.Contains(comboPartyName.Text))
                {
                    int x = 0;
                    double StockInHand = 0;
                    bool ISAvailInDatabse = false;
                    double StoreInwardsIndex = 0;
                    int SelectItem = 0;
                    bool IsAvail = false;
                    bool IsVaildDate = false;
                    bool IsFreezDate = false;
                    DateTime LastDate = new DateTime();
                    if (!CheckItemCodeAgainstItemName())
                        MessageBox.Show("Please check itemcode against ItemName");
                    else
                    {
                        if (Database.OpenConnection(Utility.MaterialConnectionString))
                        {
                            //dbo.ufn_TrimLeadingCharacters(dbo.ufn_TrimTrailingCharacters(Rtrim(Ltrim(billno)),'.'),'0')
                            Database.myreader = Database.GetExecuteReaderCommand("select billno from storeinwardspayment where partyname = '"
                                + comboPartyName.Text + "' and  (billno= '" + textBillNo.Text + "' and len(billno)>0) and yr = '"
                                    + comboYear.Text + "'");
                            if (Database.myreader.Read())
                            {
                                MessageBox.Show("Bill No is already inwarded,Please mention anothere BillNo");
                                IsAvail = true;
                            }
                            Database.myreader.Close();
                            if (!IsAvail)
                            {
                                //dbo.ufn_TrimLeadingCharacters(dbo.ufn_TrimTrailingCharacters(Rtrim(Ltrim(challanno)),'.'),'0') textChallanNo
                                Database.myreader = Database.GetExecuteReaderCommand("select  challanno from storeinwardspayment where partyname = '"
                                    + comboPartyName.Text + "' and  (challanno= '" + textBatchNo.Text + "' and len(challanno)>0) and yr = '"
                                    + comboYear.Text + "'");
                                if (Database.myreader.Read())
                                {
                                    MessageBox.Show("Challan No is already inwarded,Please mention anothere ChallanNo");
                                    IsAvail = true;
                                }
                                Database.myreader.Close();
                            }
                            DateTime FreezDate = new DateTime();
                            Database.myreader = Database.GetExecuteReaderCommand("select sysdate from storeinwardspayment where companyname = '"
                                + comboCompanyName.Text + "' and yr='" + comboYear.Text + "' order by srno desc"); //11.04.2022 for allow previous year entry until dates are not freze after year change
                            if (Database.myreader.Read())
                                LastDate = (DateTime)Database.myreader[0];
                            Database.myreader.Close();
                            Database.myreader = Database.GetExecuteReaderCommand("select max(sysdate) as sysdate from freezemrn where companyname = '"
                                + comboCompanyName.Text + "'  ");
                            if (Database.myreader.Read())
                                FreezDate = (DateTime)Database.myreader[0];
                            Database.myreader.Close();

                            if (LastDate > dateTimePicker1.Value)
                                IsVaildDate = true;

                            if (FreezDate > dateTimePicker1.Value)
                                IsFreezDate = true;

                            Database.Closeconnection();
                        }

                        if (textVehicalNo.Text == "")
                            MessageBox.Show("Please enter Vehical No");
                        else if (comboPartyName.Text == "")
                            MessageBox.Show("Please enter Party Name");
                        else if (textChallanNo.Text == "")
                            MessageBox.Show("Please enter Challan No");
                        else if (comboTransportName.Text == "")
                            MessageBox.Show("Please Enter Transport Name");
                        //else if (textMRNo.Text == "")
                        //    MessageBox.Show("Please Enter MRNNo");
                        else if (comboReportType.Text == "")
                            MessageBox.Show("Please Enter value in Report Type");
                        else if (comboCategory.Text == "")
                            MessageBox.Show("Please Enter value in Category");
                        else if (comboSubCategory.Text == "")
                            MessageBox.Show("Please Enter value in subcategory");
                        else if (Convert.ToDouble(textBillAmount.Text) != 0)
                            MessageBox.Show("Bill Amount should be  0");
                        else if (IsVaildDate)
                            MessageBox.Show("Date should be greater than last entered Inward(MRN) Date " + LastDate + "");
                        else if (IsFreezDate)
                            MessageBox.Show("Date is already freezed Select another one");
                        else if (comboDeptt.Text == "")
                            MessageBox.Show("Please Enter Deptt Name");
                        if (comboMRNGodown == null || comboMRNGodown.Text.Trim().Length == 0)
                        {
                            MessageBox.Show("Please select godown"); // MRN-GODOWN
                            return;
                        }
                        else
                        {
                            try
                            {
                                string value = "";
                                if (Database.OpenConnection(Utility.MaterialConnectionString))
                                {
                                    Database.myreader = Database.GetExecuteReaderCommand("select ISNULL(max(srno),0)  as srno from StoreInwardspayment where companyname = '"
                                       + comboCompanyName.Text + "' and yr = '" + comboYear.Text + "' ");
                                    if (Database.myreader.Read())
                                    {
                                        Prefix = Database.myreader["SrNo"].ToString();
                                        ISAvailInDatabse = true;
                                    }
                                    Database.myreader.Close();

                                    Database.myreader = Database.GetExecuteReaderCommand("select Max(isnull(SIIndex,0)) as SIIndex from StoreInwards ");
                                    if (Database.myreader.Read())
                                        StoreInwardsIndex = Utility.SafeConvertToDouble(Database.myreader["SIIndex"].ToString());
                                    Database.myreader.Close();

                                    Database.myreader = Database.GetExecuteReaderCommand("select IndentCode from FactoryInfo where Name ='"
                                       + comboCompanyName.Text + "'");
                                    if (Database.myreader.Read())
                                        value = Database.myreader[0].ToString();
                                    Database.myreader.Close();

                                    Database.Closeconnection();
                                }

                                if (ISAvailInDatabse)
                                {
                                    Prefix = Prefix.Substring(Prefix.LastIndexOf("/") + 1);
                                    if (Prefix == "0")
                                    {
                                        Prefix = value + "/" + comboYear.Text + "/" + "SII00001";
                                    }
                                    else
                                    {
                                        Utility.IncreaseValueByone(ref Prefix);
                                        Prefix = value + "/" + comboYear.Text + "/" + Prefix;
                                    }
                                }
                                else
                                    Prefix = value + "/" + comboYear.Text + "/" + "SII00001";

                                StoreInwardsIndex = StoreInwardsIndex + 1;
                                double TotalRates = 0;
                                ArrayList ArrTotalRate = new ArrayList();
                                for (int i = 0; i < TotalRows; i++)
                                {
                                    if (dataGrid1[i, 2].ToString() != "" || dataGrid1[i, 4].ToString() != ""
                                        || dataGrid1[i, 5].ToString() != "" || dataGrid1[i, 2].ToString() != "")
                                    {
                                        for (int j = 4; j <= 8; j++)
                                        {
                                            if (dataGrid1[i, j].ToString() == "")
                                                dataGrid1[i, j] = "0";
                                            Convert.ToDouble(dataGrid1[i, j].ToString());

                                        }
                                        SelectItem += 1;
                                        double rate = Convert.ToDouble(dataGrid1[i, 8].ToString()) + Convert.ToDouble(dataGrid1[i, 13].ToString())
                                             + Convert.ToDouble(dataGrid1[i, 15].ToString()) + Convert.ToDouble(dataGrid1[i, 17].ToString());
                                        TotalRates += rate;
                                        ArrTotalRate.Add(rate);

                                    }
                                }

                                if (TotalRates == 0)
                                    TotalRates = 1;

                                if (SelectItem <= 0)
                                    MessageBox.Show("Please select at Least One Item");
                                else
                                {

                                    DialogResult drs = MessageBox.Show("Do u really want to Inwards Store Entry " + Prefix, "Store Inwards",
                                                                        MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                                    if (drs.CompareTo(DialogResult.Yes) == 0)
                                    {
                                        if (Database.OpenConnection(Utility.MaterialConnectionString))
                                        {


                                            int seriesno = 0;
                                            string series = "";
                                            string MRNo = GenerateMRNNo(comboCategory.Text, comboSubCategory.Text, comboCompanyName.Text
                                                , ref seriesno, ref series);
                                            if (MRNo.Length == 0)
                                            {
                                                MessageBox.Show("MRN No is not generated for Category : [" + comboCategory.Text + "] and Subcategory :]" + comboSubCategory.Text + "]. \nPlease Check with Your ERP Department for this.");
                                                return;
                                            }
                                            blntran = false;
                                            Database.BeginTransaction();
                                            blntran = true;
                                            string TaxInvoice = "no";
                                            string FormToIssue = "no";
                                            string TypeofForm = "";
                                            string FormNo = "";
                                            string dateForm = "";
                                            if (checkTaxInvoice.Checked)
                                                TaxInvoice = "yes";
                                            if (checkFormToIssue.Checked)
                                            {
                                                FormToIssue = "yes";
                                                TypeofForm = comboTypeofForm.Text;
                                                FormNo = textFormNo.Text;
                                                dateForm = dateTimeForm.Value.ToShortDateString();
                                            }

                                            textMRNo.Text = MRNo;


                                            Database.GetExecuteNonQueryCommand("insert into storeinwardspayment(SrNo,PONo ,PartyName ,Deptt ,sysdate ,DorofBill ,VehicalNo ,BillNo ,TransportName ,LRNoDate ,ChallanNo ,MRNo ,Other ,Remarks ,CompanyName ,LoginName ,Yr ,ChallanDate ,Frieght ,PkgFwd ,OtherChg ,BillAMount ,SupplierName ,ExcisePerc ,EduCessPerc ,HiEduCessPerc ,VatPerc ,AddVatPerc ,ExciseAmount ,EduCessAmount ,HiEduCessAmount ,VatAmount ,AddVatAmount ,InwardVatType ,ReportType ,DiscAmt ,DiscAmt1 ,InsuranceAmt ,SpDutyName ,SpDutyAmt ,CombinePONo ,IndentNo ,Note ,BatchNo ,Cancel ,CourierDate ,SendTo ,BillDate ,TaxInvoice ,FormToIssue ,TypeofForm ,FormNo ,FormDate ,Cenvat ,Category ,SubCategory ,Categoryseries ,categorySeriesNo ,Billofladingnumber ,BillofEntryNumber,FOBValue,CIFValue,additionalduty,servicetax,purchaseledger,purchasetype,ExpenseHead,PaymentTerms,BLdate,RoundOff,Gate_Inward_No,Gate_Inward_Date,EWayNo,EWayDt,GodownName) values('"
                                            + Prefix + "','No PO','" + comboPartyName.Text.Trim()
                                            + "','" + comboDeptt.Text + "','" + dateTimePicker1.Value.ToString("yyyy-MM-dd")
                                            + "','" + textDorOfBill.Text + "','" + textVehicalNo.Text
                                            + "','" + textBillNo.Text + "','" + comboTransportName.Text
                                            + "','" + textLRNoDate.Text + "','" + textChallanNo.Text
                                            + "','" + textMRNo.Text + "','" + textOther.Text
                                            + "','" + textRemarks.Text + "','" + comboCompanyName.Text
                                            + "','" + FrmMain.UserName + "','" + comboYear.Text
                                            + "','" + dateTimeChallan.Value.ToString("yyyy-MM-dd") + "'," + textFrieght.Text
                                            + "," + textPkg.Text + "," + textOtherCharge.Text
                                            + "," + textBillAmount.Text + ",'" + comboPartyName.Text
                                            + "'," + textInwardExcisePer.Text + "," + textInwardEduCessPer.Text
                                            + "," + textInwardHiEduPer.Text + "," + textInwardVatPer.Text
                                            + "," + textInwardAddVatPer.Text + "," + textInwardExciseAmt.Text
                                            + "," + textInwardEduCessAmt.Text + "," + textInwardHiEduAmt.Text
                                            + "," + textInwardVatAmt.Text + "," + textInwardAddVatAmt.Text
                                            + ",'" + comboInwardType.Text + "','" + comboReportType.Text
                                            + "'," + textDiscAmt.Text + "," + textDisc1Amt.Text
                                            + "," + textInsuranceAmount.Text + ",'" + textSpDutyName.Text.Trim()
                                            + "'," + textSpDutyAmount.Text + ",'','','" + textNote.Text
                                            + "','" + textBatchNo.Text + "','','','','" + dateTimeBill.Value.ToString("yyyy-MM-dd")
                                            + "','" + TaxInvoice + "','" + FormToIssue + "','" + TypeofForm
                                            + "','" + FormNo + "','" + dateForm + "','','" + comboCategory.Text
                                            + "','" + comboSubCategory.Text + "','" + series + "'," + seriesno
                                            + ",'" + textBillofLadingNumber.Text
                                            + "','" + textBillofEntryNumber.Text
                                            + "','" + textFOBValue.Text
                                            + "','" + textCIFValue.Text + "'," + textAdditionalDuty.Text + ","
                                            + textServiceTax.Text + ",'','','"
                                            + comboExpenseHead.Text + "','',Null," + textRoundOff.Text + ",'"
                                            + txt_G_Inw_No.Text + "','" + dtp_G_Inw_Date.Value + "','"
                                            + TxtEwayNo.Text + "','" + dtpEway.Value.ToString("yyyy-MM-dd HH:mm") + "','" + MRNGodownSql() + "')"); // MRN-GODOWN

                                        }
                                        for (int i = 0; i < TotalRows; i++)
                                        {

                                            if (dataGrid1[i, 2].ToString() != "" || dataGrid1[i, 4].ToString() != ""
                                                || dataGrid1[i, 5].ToString() != "" || dataGrid1[i, 2].ToString() != "")
                                            {

                                                string ItemName = dataGrid1[i, 2].ToString();
                                                if (ItemName.Contains("'"))
                                                    ItemName = ItemName.Replace("'", "''");

                                                double BillAmount = Convert.ToDouble(textBillAmount.Text);
                                                BillAmount = BillAmount - Convert.ToDouble(textInwardExciseAmt.Text)
                                                        - Convert.ToDouble(textInwardEduCessAmt.Text)
                                                        - Convert.ToDouble(textInwardHiEduAmt.Text)
                                                        - Convert.ToDouble(textAdditionalDuty.Text);

                                                string ReturnApplicable = "";
                                                string CSTReturnApplicable = "";
                                                Database.myreader = Database.GetExecuteReaderCommand("select returnapplicable,cstreturnapplicable from factoryinfo where name = '"
                                                 + comboCompanyName.Text + "'");
                                                if (Database.myreader.Read())
                                                {
                                                    ReturnApplicable = Database.myreader[0].ToString();
                                                    CSTReturnApplicable = Database.myreader[1].ToString();
                                                }
                                                Database.myreader.Close();

                                                if (ReturnApplicable == "VAT" && ReturnApplicable == comboInwardTypeAmt.Text)
                                                    BillAmount = BillAmount - Convert.ToDouble(textInwardVatAmt.Text)
                                                      - Convert.ToDouble(textInwardAddVatAmt.Text);
                                                else if (CSTReturnApplicable == "CST" && CSTReturnApplicable == comboInwardTypeAmt.Text)
                                                    BillAmount = BillAmount - Convert.ToDouble(textInwardVatAmt.Text);

                                                double Amount = ((BillAmount * Convert.ToDouble(ArrTotalRate[i].ToString()))
                                                                                        / (TotalRates * Convert.ToDouble(dataGrid1[i, 6].ToString())));

                                                string subNcode = "No Subcode";
                                                if (dataGrid1[i, 19].ToString().Length > 0)
                                                    subNcode = dataGrid1[i, 19].ToString();
                                                string storecode = dataGrid1[i, 18].ToString();

                                                bool Isavail = Database.GetExecuteNonQueryCommand("insert into storeinwards(SrNo,PONo,SysDate,ItemName,ItemCode,ChallanQty,RecdQty,Unit,ReportType,OrderQty,PendingQty,SIIndex,IndentSubCode,Rate,Amount,LoginName,IssuedQty,DiscPer,ExcisePer,VatPer,DiscAmt,ExciseAmt,VatAmt,remarks,purpose,AcceptedQty,companyname,itemamount,itemexciseamount,Commodity,AdvlicenseNo,storecode,Purchasetransid,Qtypcs,CGSTPer,CGSTAmount,SGSTPer,SGSTAmount,IGSTPer,IGSTAmount,NetWt,HSNCODE) values('"
                                                  + Prefix + "','No PO','" + dateTimePicker1.Value.ToString("yyyy-MM-dd") + "','"
                                                  + ItemName + "','" + dataGrid1[i, 0].ToString() + "',"
                                                  + GridNum(i, 4) + "," + GridNum(i, 5)
                                                  + ",'" + dataGrid1[i, 3].ToString() + "','',0,0," + StoreInwardsIndex
                                                  + ",'" + subNcode + "'," + GridNum(i, 7) + "," + Amount.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                                  + ",'" + FrmMain.UserName + "'," + GridNum(i, 5)
                                                  + ",0,0,0,0,0,0,'" + dataGrid1[i, 10].ToString() + "','"
                                                  + dataGrid1[i, 9].ToString() + "'," + GridNum(i, 6)
                                                  + ",'" + comboCompanyName.Text + "'," + GridNum(i, 8)
                                                  + ",0,'','" + comboAdvanceLicense.Text + "','" + storecode + "',0," + Utility.SafeConvertToDouble(dataGrid1[i, 11]).ToString(System.Globalization.CultureInfo.InvariantCulture) + ","
                                                + GridNum(i, 12) + ","
                                                + GridNum(i, 13) + ","
                                                + GridNum(i, 14) + ","
                                                + GridNum(i, 15) + ","
                                                + GridNum(i, 16) + ","
                                                + GridNum(i, 17) + ","
                                                + GridNum(i, 20) + ",'"
                                                + GridText(i, 21) + "')");

                                                if (Isavail)
                                                    x = 1;



                                                /// update Stock in hand in Item Table
                                                double mrnDelta = Convert.ToDouble(dataGrid1[i, 6].ToString()); // MRN-GODOWN
                                                StockInHand = GetStock_Item(dataGrid1[i, 0].ToString());
                                                StockInHand = StockInHand + mrnDelta;
                                                PostMRNAbsolute(dataGrid1[i, 0].ToString(), StockInHand, mrnDelta, LineGodownAt(i));
                                                SaveLineGodown(Prefix, dataGrid1[i, 0].ToString(), dataGrid1[i, 18].ToString(), LineGodownAt(i));
                                                StoreInwardsIndex = StoreInwardsIndex + 1;

                                            }
                                        }

                                        if (x > 0)
                                        {
                                            MessageBox.Show("Inwards No is generated for this Inwards " + Prefix + "\n\nMRN No:" + textMRNo.Text);
                                            Database.CommitTransaction();
                                            blntran = false;
                                            //DebitNote(Prefix, StoreInwardsIndex);

                                            if (textStoreInwards.Text.Length > 0)
                                                mmCommonFunction.AllocateMRNApproval(comboCompanyName.Text, textMRNo.Text, textStoreInwards.Text, dateTimePicker1.Value);

                                            IsClear = true;
                                            dt.Rows.Clear();
                                            IsClear = false;
                                            Utility.UserInformation("Save ", "Inwards No is generated for this Inwards " + Prefix);


                                            string challno = "";
                                            string storeinwardno = Prefix;
                                            challno = "";
                                            for (int l = 0; l <= checkedListBox1.CheckedItems.Count - 1; l++)
                                            {
                                                string[] ch = checkedListBox1.CheckedItems[l].ToString().Split('(');
                                                string chno = ch[0].Trim();
                                                challno += chno + ","; //checkedListBox1.CheckedItems[l].ToString() + ",";
                                            }
                                            if (challno.Length > 0)
                                                challno = challno.Remove(challno.Length - 1);
                                            textInsuranceAmount.Text = "0";

                                            textInwardHiEduAmt.Text = "0";
                                            textInwardHiEduPer.Text = "0";
                                            textInwardEduCessPer.Text = "0";
                                            textInwardEduCessAmt.Text = "0";
                                            textInwardExciseAmt.Text = "0";
                                            textInwardExcisePer.Text = "0";
                                            textInwardVatAmt.Text = "0";
                                            textInwardVatPer.Text = "0";

                                            textInwardAddVatAmt.Text = "0";
                                            textInwardAddVatPer.Text = "0";
                                            textDiscAmt.Text = "0";
                                            textDisc1Amt.Text = "0";
                                            textBillAmount.Text = "0";
                                            textFrieght.Text = "0";
                                            textBillNo.Text = "";
                                            textChallanNo.Text = "";

                                            txt_G_Inw_No.Text = "";
                                            dtp_G_Inw_Date.Value = DateTime.Today;

                                            TxtEwayNo.Text = "";
                                            dtpEway.Value = DateTime.Today;

                                            DataRow dr;
                                            for (int i = 0; i < TotalRows; i++)
                                            {
                                                dr = dt.NewRow();
                                                dr[0] = "";
                                                dr[1] = "";
                                                dr[2] = "";
                                                dr[3] = "";
                                                dr[4] = "";
                                                dr[5] = "";
                                                dr[6] = "";
                                                dr[7] = "";
                                                dr[8] = "";
                                                dr[9] = "";
                                                dr[10] = "";
                                                dr[11] = "";
                                                dr[12] = "";
                                                dr[13] = "";
                                                dr[14] = "";
                                                dr[15] = "";
                                                dr[16] = "";
                                                dr[17] = "";
                                                dr[18] = "";
                                                dr[19] = "";
                                                dr[20] = "";
                                                dt.Rows.Add(dr);
                                            }
                                            dataGrid1.DataMember = "myDT";
                                            dataGrid1.DataSource = ds;

                                            loadJobWorkAnxx();
                                            if (comboSubCategory.Text.ToLower() == "self")
                                            {
                                                #region Open Job Inwards for Challan 5A in Despatch
                                            Challan:
                                                if (challno.Length > 0)
                                                {
                                                    frmChallan5A_Inwards frm = new frmChallan5A_Inwards(comboPartyName.Text, challno, comboCompanyName.Text, textMRNo.Text, storeinwardno); //
                                                    frm.ShowDialog();
                                                    if (frm.JobWRKNo.Length == 0)
                                                    {
                                                        DialogResult drs1 = MessageBox.Show("Consumption is not done for this Job work Challan.\nMRN will be cancle.\nDo You want to Cancle This MRN? " + Prefix, "Store Inwards",
                                                                                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                                                        if (drs1.CompareTo(DialogResult.Yes) == 0)
                                                        {
                                                            textStoreInwards.Text = Prefix;
                                                            DeleteMRN();
                                                        }
                                                        else
                                                        {
                                                            goto Challan;
                                                        }
                                                    }
                                                }
                                                #endregion
                                            }
                                            else if (comboSubCategory.Text.ToLower() == "other")
                                            {
                                                #region Added in Subsidary Order
                                                if (Database.OpenConnection(Utility.DespacthConnectionString))
                                                {
                                                    blntran = false;
                                                    Database.BeginTransaction();
                                                    blntran = true;
                                                    int srno = 0;
                                                    Database.myreader = Database.GetExecuteReaderCommand("select max(srno) from subsidiarychallanMulti ");
                                                    if (Database.myreader.Read())
                                                        srno = Convert.ToInt32(Database.myreader[0].ToString());
                                                    Database.myreader.Close();
                                                    srno = srno + 1;
                                                    Database.GetExecuteNonQueryCommand("insert into subsidiarychallanMulti (ProcessorName,ProcessorAddress,SubsidiaryName,SubsidiaryAddress,NatureOfProcessing,Year,SrNo) values('"
                                                             + comboCompanyName.Text + "','','" + comboPartyName.Text + "','','','" +
                                                             comboYear.Text + "'," + srno + ")");
                                                    DataTable dtSCOther = Database.GetDataTable("Select * from MaterialProcessing.DBO.VW_storeinwards where srno='" + storeinwardno + "'");

                                                    for (int i = 0; i <= dtSCOther.Rows.Count - 1; i++)
                                                    {
                                                        string subgroup = Convert.ToString(dtSCOther.Rows[i]["Subgroupname"]);
                                                        subgroup = (subgroup.Length == 0 ? Convert.ToString(dtSCOther.Rows[i]["groupname"]) : subgroup);
                                                        double OrderQty = Utility.SafeConvertToDouble(dtSCOther.Rows[i]["AcceptedQty"]);
                                                        string QtyUnit = Convert.ToString(dtSCOther.Rows[i]["Unit"]);
                                                        string ItemCode = Convert.ToString(dtSCOther.Rows[i]["Itemcode"]);
                                                        string HSCode = Convert.ToString(dtSCOther.Rows[i]["HSnCode"]);
                                                        string mainchallno = Convert.ToString(dtSCOther.Rows[i]["challanNo"]) +  (i == 0 ? "" : "-" + i).ToString();
                                                        string MainChallanDate = Convert.ToDateTime(dtSCOther.Rows[i]["challandate"]).ToString("yyyy-MM-dd");
                                                        Database.GetExecuteNonQueryCommand("insert into subsidiarychallanitemMulti ("
                                                         + " Year,ProcessorName,SubsidiaryBuyer,MainChallanNo,MainChallanDate,CommodityName,"
                                                         + " THeading,OrderQty,QtyUnit,BalancedQty,ChallanSrno,Itemcode,InwardNo) values('"
                                                         + comboYear.Text + "','" + comboCompanyName.Text + "','" + comboPartyName.Text + "','"
                                                         + mainchallno + "','" + MainChallanDate + "','"
                                                         + subgroup + "','" + HSCode + "','" + OrderQty + "','" + QtyUnit + "','"
                                                         + OrderQty + "'," + srno + ",'" + ItemCode + "','" + storeinwardno + "')");
                                                    }
                                                    Database.CommitTransaction();
                                                    blntran = false;
                                                    MessageBox.Show("Subsidary Challan Order : " + srno + " Generated Successfully");
                                                }
                                                #endregion
                                            }
                                            clear();
                                        }
                                    }
                                }
                            }
                            catch (Exception ex)
                            {
                                if (blntran)
                                    Database.RollBackTransaction();
                                ErrorMessageBox.Show(ex);
                            }
                        }
                    }

                }
                else
                    MessageBox.Show("Pl Mention Party Name in vendor Master");
            }
        }

        private double GetStock_Item(string Itemcode)
        {
            double StockInHand = 0;
            Database.myreader = Database.GetExecuteReaderCommand("select StkInHand from item where itemcode ='" + Itemcode + "' and CompanyName ='"
                 + comboCompanyName.Text + "'");
            if (Database.myreader.Read())
                StockInHand = Convert.ToDouble(Database.myreader["StkInHand"].ToString());
            Database.myreader.Close();
            return StockInHand;
        }

        
        // MRN-GODOWN helper: one godown for the whole MRN.
        // Store Department or a blank old MRN -> Item.StkInHand.
        // Any other name -> WareHouse.StkInHand. Same signed qty as UpdateStock_Item.
        private const string MRNStoreBook = "Store Department";
        private MrnRollMaterial mrnRolls;
        private string mrnRollPass = "";
        private bool mrnRollDone;

        private void AttachRollMaterial()
        {
            if (mrnRolls != null || comboMRNGodown == null)
                return;
            mrnRolls = new MrnRollMaterial(this, comboMRNGodown,
                delegate { return comboCompanyName.Text; },
                delegate { return comboCompanyName.SelectedValue == null ? "" : comboCompanyName.SelectedValue.ToString(); },
                delegate { return comboPartyName.Text; },
                delegate { return textBillNo.Text; },
                delegate { return dateTimePicker1.Value; },
                delegate { return ReadRollLines(); });
        }

        private void ArmRollPass(string pass)
        {
            mrnRollDone = false;
            mrnRollPass = pass;
        }

        private void ConsumeRollPass()
        {
            if (mrnRollDone || mrnRollPass.Length == 0 || mrnRolls == null)
                return;
            mrnRollDone = true;
            string pass = mrnRollPass;
            mrnRollPass = "";
            string srno = pass == "save" ? Prefix : textStoreInwards.Text;
            bool ok = pass == "delete" ? mrnRolls.Release(srno, true) : (pass == "update" ? mrnRolls.Replace(srno) : mrnRolls.Write(srno));
            if (!ok)
                throw new ApplicationException("Roll material was not saved.");
        }

        private List<MrnRollMaterial.Line> ReadRollLines()
        {
            List<MrnRollMaterial.Line> list = new List<MrnRollMaterial.Line>();
            DataTable table = ds.Tables["myDT"];
            if (table == null)
                return list;
            for (int i = 0; i < table.Rows.Count; i++)
            {
                DataRow row = table.Rows[i];
                if (row.RowState == DataRowState.Deleted)
                    continue;
                string code = Convert.ToString(row["ItemCode"]).Trim();
                string godown = Convert.ToString(row["LineGodown"]).Trim();
                if (code.Length == 0)
                    continue;
                double qty = Utility.SafeConvertToDouble(Convert.ToString(row["AcceptedQty"]));
                list.Add(new MrnRollMaterial.Line(code, qty, godown));
            }
            return list;
        }


        private string LineGodownAt(int row)
        {
            try
            {
                string name = Convert.ToString(ds.Tables["myDT"].Rows[row]["LineGodown"]).Trim();
                if (name.Length == 0)
                    return MRNStoreBook;
                return name;
            }
            catch (Exception)
            {
                return MRNStoreBook;
            }
        }

        private void LineGodownEnter(object sender, EventArgs e)
        {
            if (dataGrid1.CurrentRowIndex < 0 || cboLineGodown.Items.Count == 0)
                return;
            string now = LineGodownAt(dataGrid1.CurrentRowIndex);
            lineGodownBusy = true;
            if (cboLineGodown.Items.Contains(now))
                cboLineGodown.SelectedItem = now;
            else
                cboLineGodown.SelectedIndex = 0;
            lineGodownBusy = false;
        }

        private void LineGodownPicked(object sender, EventArgs e)
        {
            if (lineGodownBusy || dataGrid1.CurrentRowIndex < 0)
                return;
            if (cboLineGodown.Text.Length == 0)
                return;
            ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["LineGodown"] = cboLineGodown.Text;
            if (mrnRolls != null)
                mrnRolls.Sync();
        }

        private void RollLinesChanged(object sender, EventArgs e)
        {
            if (mrnRolls == null || lineGodownBusy || !IsHandleCreated)
                return;
            BeginInvoke((MethodInvoker)delegate
            {
                if (mrnRolls != null)
                    mrnRolls.Sync();
            });
        }

        private void SaveLineGodown(string srno, string itemCode, string subCode, string godown)
        {
            if (srno == null || srno.Trim().Length == 0 || itemCode == null || itemCode.Trim().Length == 0)
                return;
            string sr = srno.Replace("'", "''");
            string item = itemCode.Replace("'", "''");
            string sub = (subCode ?? "").Replace("'", "''");
            string name = (godown == null || godown.Trim().Length == 0 ? MRNStoreBook : godown.Trim()).Replace("'", "''");
            Database.GetExecuteNonQueryCommand("if object_id('dbo.MRNLineGodown') is null create table dbo.MRNLineGodown (SrNo varchar(50) not null, ItemCode varchar(50) not null, IndentSubCode varchar(80) not null, GodownName varchar(100) not null, constraint PK_MRNLineGodown primary key (SrNo, ItemCode, IndentSubCode))");
            Database.GetExecuteNonQueryCommand("delete from MRNLineGodown where SrNo='" + sr + "' and ItemCode='" + item + "' and IndentSubCode='" + sub + "'");
            Database.GetExecuteNonQueryCommand("insert into MRNLineGodown (SrNo, ItemCode, IndentSubCode, GodownName) values ('" + sr + "','" + item + "','" + sub + "','" + name + "')");
        }

        private string SavedLineGodown(string srno, string itemCode)
        {
            try
            {
                string g = Convert.ToString(Database.GetExecuteNonQueryCommand_retrun("select top 1 GodownName from MRNLineGodown where SrNo='"
                    + (srno ?? "").Replace("'", "''") + "' and ItemCode='" + (itemCode ?? "").Replace("'", "''") + "'"));
                if (g.Trim().Length > 0)
                    return g.Trim();
            }
            catch (Exception)
            {
            }
            return MRNStoreBook;
        }

        private void EnsureMRNGodownUi()
        {
            AttachRollMaterial();
            if (!rollGridHooked)
            {
                rollGridHooked = true;
                dataGrid1.MouseUp += new MouseEventHandler(RollLinesChanged);
                dataGrid1.CurrentCellChanged += new EventHandler(RollLinesChanged);
            }
            labelMRNGodown.Visible = false;
            comboMRNGodown.Visible = false;
            // MRN-GODOWN: comboMRNGodown is created in the designer, on the right of the title bar.
            if (comboMRNGodown.Items.Count > 0)
                return;
            LoadMRNGodownList();
        }

        private void LoadMRNGodownList()
        {
            if (comboMRNGodown == null)
                return;
            string keep = comboMRNGodown.Text;
            bool enabled = comboMRNGodown.Enabled;
            comboMRNGodown.Items.Clear();
            comboMRNGodown.Items.Add(MRNStoreBook);
            if (comboCompanyName.Text.Trim().Length > 0 && Database.OpenConnection(Utility.MaterialConnectionString))
            {
                Database.myreader = Database.GetExecuteReaderCommand("SELECT warehousename FROM warehousemaster WHERE companyname='"
                    + comboCompanyName.Text.Replace("'", "''") + "' ORDER BY warehousename");
                while (Database.myreader.Read())
                {
                    string name = Database.myreader[0].ToString().Trim();
                    if (name.Length > 0 && !comboMRNGodown.Items.Contains(name))
                        comboMRNGodown.Items.Add(name);
                }
                Database.myreader.Close();
            }
            if (keep.Length > 0 && comboMRNGodown.Items.Contains(keep))
                comboMRNGodown.Text = keep;
            else if (comboMRNGodown.Items.Count > 0)
                comboMRNGodown.SelectedIndex = 0;
            comboMRNGodown.Enabled = enabled;
            lineGodownBusy = true;
            cboLineGodown.Items.Clear();
            foreach (object item in comboMRNGodown.Items)
                cboLineGodown.Items.Add(item);
            lineGodownBusy = false;
        }

        private bool IsStoreBook(string godown)
        {
            string g = (godown ?? "").Trim();
            return g.Length == 0
                || string.Equals(g, MRNStoreBook, StringComparison.OrdinalIgnoreCase)
                || string.Equals(g, "Store Godown", StringComparison.OrdinalIgnoreCase);
        }

        private string MRNGodownName()
        {
            if (comboMRNGodown == null || comboMRNGodown.Text.Trim().Length == 0)
                return MRNStoreBook;
            return comboMRNGodown.Text.Trim();
        }

        private string MRNGodownSql()
        {
            return MRNGodownName().Replace("'", "''");
        }

        private void ApplySavedMRNGodown(string srno)
        {
            EnsureMRNGodownUi();
            string saved = "";
            if (srno != null && srno.Trim().Length > 0 && Database.OpenConnection(Utility.MaterialConnectionString))
            {
                Database.myreader = Database.GetExecuteReaderCommand("select isnull(GodownName,'') from storeinwardspayment where srno = '"
                    + srno.Replace("'", "''") + "'");
                if (Database.myreader.Read())
                    saved = Database.myreader[0].ToString().Trim();
                Database.myreader.Close();
            }
            if (saved.Length == 0)
                saved = MRNStoreBook;
            if (!comboMRNGodown.Items.Contains(saved))
                comboMRNGodown.Items.Add(saved);
            comboMRNGodown.Text = saved;
            comboMRNGodown.Enabled = srno == null || srno.Trim().Length == 0;
        }

        private void ResetMRNGodownForNew()
        {
            EnsureMRNGodownUi();
            comboMRNGodown.Enabled = true;
            LoadMRNGodownList();
            if (comboMRNGodown.Items.Contains(MRNStoreBook))
                comboMRNGodown.Text = MRNStoreBook;
            comboMRNGodown.Enabled = true;
        }

        private double ConvertMRNStockQty(string itemCode, double stock, string poUnit)
        {
            string itemunit = "";
            Database.myreader = Database.GetExecuteReaderCommand("select unit from item where itemcode ='"
                + itemCode.Replace("'", "''") + "' and CompanyName ='" + comboCompanyName.Text.Replace("'", "''") + "'");
            if (Database.myreader.Read())
                itemunit = Database.myreader["unit"].ToString();
            Database.myreader.Close();
            if (poUnit == "MT" && (itemunit == "KG" || itemunit == "KGS"))
                stock = stock * 1000;
            return stock;
        }

        private void UpdateWarehouseStock(string itemCode, double stock, string godown)
        {
            string code = itemCode.Replace("'", "''");
            string company = comboCompanyName.Text.Replace("'", "''");
            string wh = godown.Replace("'", "''");
            int rec = Convert.ToInt32(Database.GetExecuteNonQueryCommand_retrun("Select count(*) from Warehouse where itemcode='"
                + code + "' and companyname='" + company + "' and warehousename='" + wh + "'"));
            if (rec == 0)
            {
                Database.GetExecuteNonQueryCommand("Insert into warehouse (ItemCode,ItemName,GroupName,Deptt,Minlevel,Maxlevel,ReOrder,Unit,StkInHand,TypeVendor,NameVendor,EmailVendor,QtyOrder,MnthlyConsum,Rate,CompanyName,LoginName,Dummy1,OpeningStock,SubGroupName,WareHouseName) "
                    + "select ItemCode,ItemName,GroupName,Deptt,Minlevel,Maxlevel,ReOrder,Unit,0 StkInHand,TypeVendor,NameVendor,EmailVendor,QtyOrder,MnthlyConsum,Rate,CompanyName,LoginName,Dummy1,OpeningStock,SubGroupName,'"
                    + wh + "' from item where itemcode='" + code + "' and companyname='" + company + "'");
            }
            Database.GetExecuteNonQueryCommand("update warehouse set StkInHand = isnull(StkInHand,0) + (" + stock
                + ") where itemcode = '" + code + "' and CompanyName = '" + company + "' and WareHouseName = '" + wh + "'");
        }

        private void PostMRNAbsolute(string itemCode, double newStoreStock, double delta)
        {
            PostMRNAbsolute(itemCode, newStoreStock, delta, MRNGodownName());
        }

        private void PostMRNAbsolute(string itemCode, double newStoreStock, double delta, string godownName)
        {
            string godown = godownName == null || godownName.Trim().Length == 0 ? MRNGodownName() : godownName.Trim();
            if (IsStoreBook(godown))
                UpdateStock_Item(itemCode, newStoreStock);
            else
                UpdateWarehouseStock(itemCode, delta, godown);
            ConsumeRollPass();
        }

        private void UpdateStock_Item(string ItemCode, double Stock)
        {
            Database.GetExecuteNonQueryCommand("update item set stkInhand = " + Stock
                                 + "where itemcode = '" + ItemCode + "' and Companyname = '"
                                 + comboCompanyName.Text + "'");
        }

        private void Readdata(bool IsCondition)
        {
            try
            {
                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {

                    string condition = " and billamount = 0";
                    Database.myreader = Database.GetExecuteReaderCommand("select * from mrnmodificationrequest where Storeinwardno = '"
                                  + textStoreInwards.Text + "' and status = 'Approved' ");
                    while (Database.myreader.Read())
                        condition = "";
                    Database.myreader.Close();

                    if (textStoreInwards.Text == (string)Database.GetExecuteScalarCommand_return("SELECT TOP 1 SrNo FROM Vw_StoreInwards ORDER BY SysDate DESC"))
                        condition = "";

                    if (IsCondition)
                        condition = "";

                    string companyname = "";
                    string PartyName = "";
                    Database.myreader = Database.GetExecuteReaderCommand("select companyname,PartyName from Vw_StoreInwards where SrNo = '"
                                  + textStoreInwards.Text + "' and PONo = 'No PO' order by siindex ");
                    if (Database.myreader.Read())
                    {
                        companyname = Database.myreader[0].ToString();
                        PartyName = Database.myreader[1].ToString();
                    }
                    Database.myreader.Close();

                    comboCompanyName.Text = companyname;
                    ApplySavedMRNGodown(textStoreInwards.Text); // MRN-GODOWN
                    if (!comboPartyName.Items.Contains(PartyName))
                        comboPartyName.Items.Add(PartyName);
                    comboPartyName.Text = PartyName;
                    ArrItemCode.Clear();
                    dt.Rows.Clear();
                    DataRow dr;
                    //DateTime Sydate = dateTimePicker1.Value;

                    if (condition == "")
                    {
                        DtChallanQty.ReadOnly = false;
                        DtRecdQty.ReadOnly = false;
                        DtAcceptedQty.ReadOnly = false;
                    }
                    else
                    {
                        DtChallanQty.ReadOnly = true;
                        DtRecdQty.ReadOnly = true;
                        DtAcceptedQty.ReadOnly = true;
                    }


                    Database.OpenConnection(Utility.MaterialConnectionString);
                    Database.myreader = Database.GetExecuteReaderCommand("select * from Vw_StoreInwards where SrNo = '"
                                  + textStoreInwards.Text + "' and PONo = 'No PO' " + condition + "  order by siindex ");
                    if (Database.myreader.HasRows)
                    {
                        while (Database.myreader.Read())
                        {
                            btnUpdate.Enabled = true;
                            btnSave.Enabled = false;
                            ArrItemCode.Add(Database.myreader["SIIndex"].ToString());
                            dr = dt.NewRow();
                            dr[0] = Database.myreader["ItemCode"].ToString();
                            dr[1] = Database.myreader["ItemName"].ToString();
                            dr[2] = Database.myreader["Unit"].ToString();
                            dr[3] = Database.myreader["ChallanQty"].ToString();
                            dr[4] = Database.myreader["RecdQty"].ToString();
                            dr[5] = Database.myreader["AcceptedQty"].ToString();
                            dr[6] = Database.myreader["Rate"].ToString();
                            dr[7] = Database.myreader["ItemAmount"].ToString();
                            dr[8] = Database.myreader["Purpose"].ToString();
                            dr[9] = Database.myreader["Expr1"].ToString();
                            dr[10] = Database.myreader["Qtypcs"].ToString();
                            dr[11] = Database.myreader["CGSTPer"].ToString();
                            dr[12] = Database.myreader["CGSTAmount"].ToString();
                            dr[13] = Database.myreader["SGSTPer"].ToString();
                            dr[14] = Database.myreader["SGSTAmount"].ToString();
                            dr[15] = Database.myreader["IGSTPer"].ToString();
                            dr[16] = Database.myreader["IGSTAmount"].ToString();
                            dr[17] = Convert.ToString(Database.myreader["IndentSubCode"]);
                            dr[18] = Convert.ToString(Database.myreader["IndentNo1"]);
                            dr[19] = Convert.ToString(Database.myreader["NetWt"]);
                            dr[20] = Utility.SafeConvertToDouble(Database.myreader["HSNCODE"]);



                            dateTimePicker1.Value = (DateTime)Database.myreader["sysDate"];
                            comboPartyName.Text = Database.myreader["PartyName"].ToString();
                            comboDeptt.Text = Database.myreader["Deptt"].ToString();
                            textDorOfBill.Text = Database.myreader["DorOfBill"].ToString();
                            textVehicalNo.Text = Database.myreader["VehicalNo"].ToString();
                            textBillNo.Text = Database.myreader["BillNo"].ToString();
                            comboTransportName.Text = Database.myreader["TransportName"].ToString();
                            textLRNoDate.Text = Database.myreader["LRNoDate"].ToString();
                            textChallanNo.Text = Database.myreader["ChallanNo"].ToString();
                            textMRNo.Text = Database.myreader["Mrno"].ToString();
                            textOther.Text = Database.myreader["Other"].ToString();
                            textRemarks.Text = Database.myreader["Remarks"].ToString();
                            companyname = Database.myreader["CompanyName"].ToString();
                            dateTimeChallan.Text = Database.myreader["ChallanDate"].ToString();

                            comboCompanyName.Enabled = false;

                            textInwardExcisePer.Text = Database.myreader["ExcisePerc"].ToString();
                            textInwardEduCessPer.Text = Database.myreader["EduCessPerc"].ToString();
                            textInwardHiEduPer.Text = Database.myreader["HiEduCessPerc"].ToString();

                            textInwardVatPer.Text = Database.myreader["VatPerc"].ToString();
                            textInwardAddVatPer.Text = Database.myreader["AddVatPerc"].ToString();

                            textInwardExciseAmt.Text = Database.myreader["ExciseAmount"].ToString();
                            textInwardEduCessAmt.Text = Database.myreader["EduCessAmount"].ToString();
                            textInwardHiEduAmt.Text = Database.myreader["HiEduCessAmount"].ToString();

                            textInwardVatAmt.Text = Database.myreader["VatAmount"].ToString();
                            textInwardAddVatAmt.Text = Database.myreader["AddVatAmount"].ToString();

                            comboInwardType.Text = Database.myreader["InwardVatType"].ToString();

                            comboReportType.Text = Database.myreader["ReportType"].ToString();

                            textDiscAmt.Text = Database.myreader["InwardDiscAmt"].ToString();
                            textDisc1Amt.Text = Database.myreader["DiscAmt1"].ToString();
                            textInsuranceAmount.Text = Database.myreader["InsuranceAmt"].ToString();
                            textSpDutyName.Text = Database.myreader["SpDutyName"].ToString();
                            textSpDutyAmount.Text = Database.myreader["SpDutyAmt"].ToString();

                            comboReportType.Text = Database.myreader["Expr2"].ToString();
                            textSupplierName.Text = Database.myreader["SupplierName"].ToString();
                            textBillAmount.Text = Database.myreader["BillAmount"].ToString();

                            textNote.Text = Database.myreader["Note"].ToString();
                            textBatchNo.Text = Database.myreader["BatchNo"].ToString();
                            textRemarks.Text = Database.myreader["Remarks"].ToString();

                            dateTimeBill.Text = Database.myreader["BillDate"].ToString();

                            if (Database.myreader["TaxInvoice"].ToString() == "yes")
                                checkTaxInvoice.Checked = true;
                            else
                                checkTaxInvoice.Checked = false;

                            if (Database.myreader["FormToIssue"].ToString() == "yes")
                            {
                                checkFormToIssue.Checked = true;
                                comboTypeofForm.Text = Database.myreader["TypeofForm"].ToString();
                                textFormNo.Text = Database.myreader["FormNo"].ToString();
                                dateTimeForm.Text = Database.myreader["FormDate"].ToString();
                            }
                            else
                                checkFormToIssue.Checked = false;

                            comboAdvanceLicense.Text = Database.myreader["advlicenseno"].ToString();
                            textBillofLadingNumber.Text = Database.myreader["BillofLadingNumber"].ToString();
                            textBillofEntryNumber.Text = Database.myreader["BillofEntryNumber"].ToString();
                            textFOBValue.Text = Database.myreader["FOBValue"].ToString();
                            textCIFValue.Text = Database.myreader["CIFValue"].ToString();

                            textAdditionalDuty.Text = Database.myreader["AdditionalDuty"].ToString();
                            textServiceTax.Text = Database.myreader["ServiceTax"].ToString();
                            comboExpenseHead.Text = Database.myreader["ExpenseHead"].ToString();
                            TxtEwayNo.Text = Convert.ToString(Database.myreader["EWayNo"]);
                            dtpEway.Value = Convert.ToDateTime(Database.myreader["EWayDt"]);


                            txt_G_Inw_No.Text = Convert.ToString(Database.myreader["Gate_Inward_No"]);
                            dtp_G_Inw_Date.Value = Convert.ToDateTime(Database.myreader["Gate_Inward_Date"]);

                            comboCategory.Text = Convert.ToString(Database.myreader["category"]);
                            comboSubCategory.Text = Convert.ToString(Database.myreader["SubCategory"]);
                            dt.Rows.Add(dr);
                        }
                        textNoofRows.Text = ArrItemCode.Count.ToString();
                    }
                    else
                    {
                        Database.myreader.Close();
                        Utility.CheckStoreInwardNo("No PO No Indent", textStoreInwards.Text, condition);
                    }
                    Database.myreader.Close();
                    dataGrid1.DataMember = "myDT";
                    dataGrid1.DataSource = ds;
                    Database.Closeconnection();
                    TotalRows = 0;// UPDATE MODE NEEDS TO RESET VARIBLE
                    //comboCompanyName.Text = companyname;
                }
            }
            catch (Exception ex)
            {
                btnSave.Enabled = true;
                btnUpdate.Enabled = false;
                ErrorMessageBox.Show(ex);
            }
        }

        private void textStoreInwards_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            Readdata(false);
        }

        private void btnInit_Click(object sender, EventArgs e)
        {
            clear();
        }
        private void clear()
        {
            IsPurchaseRegister = false;
            textNoofRows.Enabled = true;
            btnSave.Enabled = true;
            btnUpdate.Enabled = false;
            comboCompanyName.Enabled = true;
            cboItemName.Enabled = true;
            textStoreInwards.Text = "";
            ResetMRNGodownForNew(); // MRN-GODOWN
            textRemarks.Text = "";
            textMRNo.Text = "";
            dt.Rows.Clear();
            checkedListBox1.Items.Clear();
            comboPartyName.Items.Clear();
            comboCategory.Enabled = true;    //01.May.2021
            comboReportType.Enabled = true;  //01.May.2021
            comboSubCategory.Enabled = true;  //01.May.2021

            if (Database.OpenConnection(Utility.MaterialConnectionString))
            {
                string strsql = ("select firmname from vendor where isnull(IsClosed,0)=0  order by firmname");
                mmCommonFunction.Loadcombo(comboPartyName, strsql, Utility.MaterialConnectionString);
            }
            DataRow dr;
            TotalRows = 10;//AT INITLIZE RESET TO 10 - 26.09.2020
            textNoofRows.Text = TotalRows.ToString();//AT INITLIZE RESET TO 10 - 26.09.2020
            for (int i = 0; i < TotalRows; i++)
            {
                dr = dt.NewRow();
                dr[0] = "";
                dr[1] = "";
                dr[2] = "";
                dr[3] = "";
                dr[4] = "";
                dr[5] = "";
                dr[6] = "";
                dr[7] = "";
                dr[8] = "";
                dr[9] = "";
                dr[10] = "";
                dr[11] = "";
                dr[12] = "";
                dr[13] = "";
                dr[14] = "";
                dr[15] = "";
                dr[16] = "";
                dr[17] = "";
                dr[18] = "";
                dr[19] = "";
                dt.Rows.Add(dr);
            }
            textNote.Text = "";
            dataGrid1.DataMember = "myDT";
            dataGrid1.DataSource = ds;
            textInsuranceAmount.Text = "0";
            textInwardHiEduAmt.Text = "0";
            textInwardHiEduPer.Text = "0";
            textInwardEduCessPer.Text = "0";
            textInwardEduCessAmt.Text = "0";
            textInwardExciseAmt.Text = "0";
            textInwardExcisePer.Text = "0";
            textInwardVatAmt.Text = "0";
            textInwardVatPer.Text = "0";
            textInwardAddVatAmt.Text = "0";
            textInwardAddVatPer.Text = "0";
            textDiscAmt.Text = "0";
            textDisc1Amt.Text = "0";
            textBillAmount.Text = "0";
            textFrieght.Text = "0";
            textSpDutyName.Text = "";
            textSpDutyAmount.Text = "0";
            textAdditionalDuty.Text = "0";
            textServiceTax.Text = "0";
            textPkg.Text = "0";
            textOtherCharge.Text = "0";
            checkFormToIssue.Checked = false;
            checkTaxInvoice.Checked = false;
            comboTypeofForm.Text = "";
            textFormNo.Text = "";
            textDorOfBill.Text = "";
            comboDeptt.Text = "";
            textBatchNo.Text = "";
            textLRNoDate.Text = "";
            textBillNo.Text = "";
            textRemarks.Text = "";
            textVehicalNo.Text = "";
            textChallanNo.Text = "";
            comboTransportName.Text = "";
            comboExpenseHead.Text = "";
            DtChallanQty.ReadOnly = false;
            DtRecdQty.ReadOnly = false;
            DtAcceptedQty.ReadOnly = false;
            textChallanNo.Enabled = true;
            txt_G_Inw_No.Text = "";
            dtp_G_Inw_Date.Value = DateTime.Today;
            checkedListBox1.Items.Clear();
            checkedListBox1.Text = "";
            TxtEwayNo.Text = "";
            dtpEway.Value = DateTime.Today;
            comboPartyName.Text = "";
            //loadJobWorkAnxx();
        }
        private void btnUpdate_Click(object sender, EventArgs e)
        {
            ArmRollPass("update");
            bool blnTran = false;
            DataTable dtChallanLst = new DataTable();
            #region Check with Already Accounting Entry done for Job-In Or Not 26.09.2020
            if (Database.OpenConnection(Utility.MaterialConnectionString))
            {
                string strsql = "select COUNT(*) from ( select StoreInwardNo from PurchaseVoucher where StoreInwardNo='" + textStoreInwards.Text + "' and companyname='" + comboCompanyName.Text + "' " +
                    " union select inwardno from Journal where  companyname='" + comboCompanyName.Text + "' AND InwardNo='" + textStoreInwards.Text + "') A ";
                int reccount = (int)Database.GetExecuteNonQueryCommand_retrun(strsql);
                if (reccount > 0)
                {
                    MessageBox.Show("Accounting Entry is already Done.\nYou can't change MRN Entry");
                    return;
                }
            }
            #endregion
            #region 21.08.2020
            if (Database.OpenConnection(Utility.MaterialConnectionString))
            {
                if (txt_G_Inw_No.Text.Length == 0)
                {
                    MessageBox.Show("Please Enter Gate Inward No ");
                    return;
                }
                //Check with Entered Gate Inwards No 
                string GIWNo = Convert.ToString(Database.GetExecuteNonQueryCommand_retrun("Select Gate_Inward_No from StoreInwardsPayment where Srno='"
                    + textStoreInwards.Text + "'"));
                if (GIWNo.ToString().ToLower() != txt_G_Inw_No.Text.ToLower())
                {
                    int rec = Convert.ToInt32(Database.GetExecuteNonQueryCommand_retrun("Select Count(*) from StoreInwardsPayment where Gate_Inward_No='" + txt_G_Inw_No.Text
                        + "' and CompanyName='" + comboCompanyName.Text + "' and sysdate between '" + AccountCommonFunction.StartYear(comboYear.Text, "Fromdate").ToString("yyyy-MM-dd")
                        + "' and Getdate()"));
                    if (rec > 0)
                    {
                        MessageBox.Show("Gate Inward No : " + txt_G_Inw_No.Text + "  is already enterd for current financial year.");
                        return;
                    }
                }
            }
            #endregion
            #region Bill date lock as per Voucher Type Lock In Accounts.14.09.2020 Remove check as required to allow entry in Bill Date
            //if (!Utility.CheckAccountVoucherDateFreeze(dateTimeBill.Value, comboCompanyName.Text, "Purchase"))
            //{
            //    MessageBox.Show("This Bill date freezed");
            //    dateTimeBill.Focus();
            //    return;
            //}
            #endregion
            if (comboPartyName.Text.Length == 0 || comboPartyName.Text.Trim() == "")
            {
                MessageBox.Show("Please Select Vendor Name");
                return;
            }
            if (!mmCommonFunction.IsMSMEValidate(comboPartyName.Text))
            {
                MessageBox.Show("Please Update MSME Option in Vendor Master");
                return;
            }
            #region Check for HSnCode
            for (int i = 0; i < ArrItemCode.Count + TotalRows; i++)
            {
                if (dataGrid1[i, 0].ToString() != "")
                {
                    #region check with HSN and Netwt 27.09.2021
                    using (System.Data.SqlClient.SqlConnection con = new System.Data.SqlClient.SqlConnection(Utility.MaterialConnectionString))
                    {
                        con.Open();
                        string str = "select isNull(hsncode,''),deptt from item where itemcode = '" +
                       dataGrid1[i, 3].ToString() + "' and companyname ='" + comboCompanyName.Text + "'";

                        System.Data.SqlClient.SqlCommand command = new System.Data.SqlClient.SqlCommand(str, con);
                        System.Data.SqlClient.SqlDataReader reader = command.ExecuteReader();
                        if (reader.Read())
                        {
                            string st = Convert.ToString(reader[0]);
                            double Netwt = Utility.SafeConvertToDouble(dataGrid1[i, 20]);

                            if (st.Length == 0)
                            {
                                MessageBox.Show("Please mention HSN Code in Item :-" + dataGrid1[i, 2].ToString());
                                return;
                            }
                            if (st != dataGrid1[i, 21].ToString())
                            {
                                ds.Tables["myDT"].Rows[i]["hsncode"] = st;
                            }
                            if (Netwt == 0)
                            {
                                string deptt = Convert.ToString(reader[1]).ToLower();
                                if (deptt == "rm" || deptt == "SF" || deptt == "FG" || deptt == "RM Consumables")
                                {
                                    MessageBox.Show("Please Enter Netwt for Selected Item");
                                    return;
                                }

                            }
                        }
                    }
                    #endregion
                    //string st = Convert.ToString(Database.GetExecuteNonQueryCommand_retrun("select isNull(hsncode,'') from item where itemcode = '" +
                    //    dataGrid1[i, 0].ToString() + "' and companyname ='" + comboCompanyName.Text + "'"));
                    //if (st.Length == 0)
                    //{
                    //    MessageBox.Show("Please mention HSN Code in Item :-" + dataGrid1[i, 2].ToString());
                    //    return;
                    //}
                    //else
                    //{
                    //    if (st != dataGrid1[i, 21].ToString())
                    //    {
                    //        ds.Tables["myDT"].Rows[i]["hsncode"] = st;
                    //    }
                    //}
                }
            }
            #endregion
            int VenCnt = mmCommonFunction.VendorLedgerName(comboPartyName.Text, comboCompanyName.Text, dateTimePicker1.Value);
            if (VenCnt == 0)
            {
                MessageBox.Show("No Account Ledger Found for this Vendor.\nPlease Ask Account Dept to create Ledger for this Vendor");
                return;
            }
            #region 14.09.2020 Remove check as required to allow entry in Bill Date
            //if (dateTimeBill.Value >= dateTimePicker1.Value.AddDays(30) || dateTimeBill.Value <= dateTimePicker1.Value.AddDays(-30))
            //{
            //    MessageBox.Show("Pl fill proper bill date");
            //}
            #endregion
            //if (dateTimeChallan.Value >= dateTimePicker1.Value.AddDays(30) || dateTimeChallan.Value <= dateTimePicker1.Value.AddDays(-30))
            //{
            //    MessageBox.Show("Pl fill proper Challan date");
            //}
            if (IsNumeric(textRoundOff.Text) == false)
                MessageBox.Show("Please enter  proper round off value");
            else
            {
                if (comboPartyName.Items.Contains(comboPartyName.Text))
                {

                    DateTime updatedate = new DateTime(2011, 11, 6);

                    if (Convert.ToDouble(textBillAmount.Text) != 0 && dateTimePicker1.Value > updatedate)
                        MessageBox.Show("Bill Amount should be 0");
                    else
                    {

                        try
                        {

                            #region Check Jobwork Challan for this invoice
                            if (Database.OpenConnection(Utility.MaterialConnectionString))
                            {
                                int Rec = Convert.ToInt32(Database.GetExecuteNonQueryCommand_retrun("select count(*) from Challan5AInward where companyname='" +
                                        comboCompanyName.Text + "' and InwardNo='" + textStoreInwards.Text + "' "));
                                if (Rec > 0)
                                {
                                    DialogResult drs = MessageBox.Show("Job Work Inward found with this MRN.\nDo you still wants to update it?", "", MessageBoxButtons.YesNo);
                                    if (drs == DialogResult.No)
                                        return;
                                    dtChallanLst = Database.GetDataTable("select itemcode,sum(acceptedqty) acceptedqty  from StoreInwards where companyname='" +
                                        comboCompanyName.Text + "' and SRNO='" + textStoreInwards.Text + "' group by itemcode ");
                                }
                            }
                            #endregion
                            string ReturnApplicable = "";
                            string CSTReturnApplicable = "";
                            Database.myreader = Database.GetExecuteReaderCommand("select returnapplicable,cstreturnapplicable from factoryinfo with(nolock) where name = '"
                             + comboCompanyName.Text + "'");
                            if (Database.myreader.Read())
                            {
                                ReturnApplicable = Database.myreader[0].ToString();
                                CSTReturnApplicable = Database.myreader[1].ToString();
                            }
                            Database.myreader.Close();
                            //for (int i = 0; i < ArrItemCode.Count; i++)
                            for (int i = 0; i < ArrItemCode.Count + TotalRows; i++)
                            {
                                double StockInHand = 0;
                                double DiffrenceChallanQty = 0;
                                double DiffrenceRecdQty = 0;
                                if (Database.OpenConnection(Utility.MaterialConnectionString))
                                {
                                    if (i < ArrItemCode.Count)
                                    {
                                        Database.myreader = Database.GetExecuteReaderCommand("select ChallanQty,AcceptedQty from StoreInwards with(nolock) where SIIndex = '"
                                            + ArrItemCode[i].ToString() + "' and srno = '" + textStoreInwards.Text + "'");
                                        if (Database.myreader.Read())
                                        {
                                            DiffrenceChallanQty = Convert.ToDouble(dataGrid1[i, 4]) - Convert.ToDouble(Database.myreader["ChallanQty"].ToString());
                                            DiffrenceRecdQty = Convert.ToDouble(dataGrid1[i, 6]) - Convert.ToDouble(Database.myreader["AcceptedQty"].ToString());
                                        }
                                        Database.myreader.Close();
                                    }
                                    double TotalRates = 0;
                                    ArrayList ArrTotalRate = new ArrayList();
                                    for (int k = 0; k < ArrItemCode.Count + TotalRows; k++)
                                    {
                                        if (dataGrid1[k, 2].ToString() != "" || dataGrid1[k, 4].ToString() != ""
                                            || dataGrid1[k, 5].ToString() != "" || dataGrid1[k, 2].ToString() != "")
                                        {
                                            for (int j = 4; j <= 8; j++)
                                            {
                                                if (dataGrid1[k, j].ToString() == "")
                                                    dataGrid1[k, j] = "0";
                                                Convert.ToDouble(dataGrid1[k, j].ToString());

                                            }
                                            TotalRates += Convert.ToDouble(dataGrid1[k, 8].ToString());
                                            ArrTotalRate.Add(dataGrid1[k, 8].ToString());

                                        }
                                    }

                                    if (TotalRates == 0)
                                        TotalRates = 1;

                                    blnTran = false;
                                    Database.BeginTransaction();
                                    blnTran = true;
                                    StockInHand = GetStock_Item(dataGrid1[i, 0].ToString());
                                    StockInHand = StockInHand + DiffrenceRecdQty;
                                    PostMRNAbsolute(dataGrid1[i, 0].ToString(), StockInHand, DiffrenceRecdQty, LineGodownAt(i)); // MRN-GODOWN
                                    //Update value in Purchase Order

                                    string ItemName = dataGrid1[i, 2].ToString();
                                    if (ItemName.Contains("'"))
                                        ItemName = ItemName.Replace("'", "''");

                                    double Amount = 0;
                                    double BillAmount = Convert.ToDouble(textBillAmount.Text);
                                    BillAmount = BillAmount - Convert.ToDouble(textInwardExciseAmt.Text)
                                                        - Convert.ToDouble(textInwardEduCessAmt.Text)
                                                        - Convert.ToDouble(textInwardHiEduAmt.Text)
                                                        - Convert.ToDouble(textAdditionalDuty.Text);


                                    if (ReturnApplicable == "VAT" && ReturnApplicable == comboInwardTypeAmt.Text)
                                        BillAmount = BillAmount - Convert.ToDouble(textInwardVatAmt.Text)
                                          - Convert.ToDouble(textInwardAddVatAmt.Text);
                                    else if (CSTReturnApplicable == "CST" && CSTReturnApplicable == comboInwardTypeAmt.Text)
                                        BillAmount = BillAmount - Convert.ToDouble(textInwardVatAmt.Text);

                                    if (comboCompanyName.Text == "Oswal Extrusion Limited - Aslali")
                                    {
                                        if (dataGrid1[i, 6].ToString() == "0")
                                            Amount = 0;
                                        else
                                            Amount = Math.Round((Convert.ToDouble(ArrTotalRate[i].ToString()) * Convert.ToDouble(textInwardExcisePer.Text)) / 100, 2);
                                        Amount += TotalRates;
                                    }
                                    else
                                    {
                                        if (dataGrid1[i, 6].ToString() == "0")
                                            Amount = 0;
                                        else
                                            Amount = ((BillAmount * Convert.ToDouble(ArrTotalRate[i].ToString()))
                                                                                               / (TotalRates * Convert.ToDouble(dataGrid1[i, 6].ToString())));
                                    }

                                    if (Database.GetExecuteNonQueryCommand("update StoreInwards set Unit = '" + dataGrid1[i, 3].ToString()
                                                    + "',ChallanQty = " + GridNum(i, 4)
                                                    + ",RecdQty = " + GridNum(i, 5)
                                                    + ",AcceptedQty = " + GridNum(i, 6)
                                                    + ",Rate = " + GridNum(i, 7)
                                                    + ",Amount = " + Amount.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                                    + ",ItemName = '" + ItemName
                                                    + "',ItemCode = '" + dataGrid1[i, 0].ToString()
                                                    + "',ItemAmount = " + GridNum(i, 8)
                                                    + " ,advlicenseno = '" + comboAdvanceLicense.Text
                                                    + "',CGSTPer = " + GridNum(i, 12)
                                                    + ",CGSTAmount = " + GridNum(i, 13)
                                                    + ",SGSTPer = " + GridNum(i, 14)
                                                    + ",SGSTAmount = " + GridNum(i, 15)
                                                    + ",IGSTPer = " + GridNum(i, 16)
                                                    + ",IGSTAmount = " + GridNum(i, 17)
                                                    + ",storecode='" + dataGrid1[i, 18].ToString()
                                                    + "',IndentSubCode='" + dataGrid1[i, 19].ToString() + "'"
                                                    + ",NetWt=" + GridNum(i, 20)
                                                    + ",HSNCODE=" + Utility.SafeConvertToDouble(dataGrid1[i, 21].ToString())
                                                    + " where SIIndex = '" + (i < ArrItemCode.Count ? ArrItemCode[i].ToString() : "")
                                                    + "' and srno = '" + textStoreInwards.Text + "'"))
                                    {
                                        if (i == ArrItemCode.Count + TotalRows - 1)
                                        {
                                            string TaxInvoice = "no";
                                            string FormToIssue = "no";
                                            string TypeofForm = "";
                                            string FormNo = "";
                                            string dateForm = "";
                                            if (checkTaxInvoice.Checked)
                                                TaxInvoice = "yes";
                                            if (checkFormToIssue.Checked)
                                            {
                                                FormToIssue = "yes";
                                                TypeofForm = comboTypeofForm.Text;
                                                FormNo = textFormNo.Text;
                                                dateForm = dateTimeForm.Value.ToShortDateString();
                                            }
                                            if (Database.GetExecuteNonQueryCommand("update StoreInwardsPayment set Partyname = '" + comboPartyName.Text
                                                            + "',DorOfBill = '" + textDorOfBill.Text
                                                            + "',VehicalNo = '" + textVehicalNo.Text
                                                            + "',BillNo = '" + textBillNo.Text
                                                            + "',TransportName = '" + comboTransportName.Text
                                                            + "',LRNoDate = '" + textLRNoDate.Text
                                                            + "',ChallanNo = '" + textChallanNo.Text
                                                            + "',MRNO = '" + textMRNo.Text
                                                            + "',Other = '" + textOther.Text
                                                            + "',Remarks = '" + textRemarks.Text
                                                            + "',ChallanDate = '" + dateTimeChallan.Value.ToString("yyyy-MM-dd")
                                                            + "', Frieght = " + textFrieght.Text
                                                            + ",PkgFwd = " + textPkg.Text
                                                            + ",OtherChg = " + textOtherCharge.Text
                                                            + ",BillAmount = " + textBillAmount.Text
                                                            + ",ExcisePerc = " + textInwardExcisePer.Text
                                                            + ",EduCessPerc = " + textInwardEduCessPer.Text
                                                            + ",HiEduCessPerc = " + textInwardHiEduPer.Text
                                                            + ",VatPerc = " + textInwardVatPer.Text
                                                            + ",AddVatPerc= " + textInwardAddVatPer.Text
                                                            + ",ExciseAmount = " + textInwardExciseAmt.Text
                                                            + ",HiEduCessAmount =" + textInwardHiEduAmt.Text
                                                            + ",EduCessAmount = " + textInwardEduCessAmt.Text
                                                            + ",VatAmount = " + textInwardVatAmt.Text
                                                            + ",AddVatAmount = " + textInwardAddVatAmt.Text
                                                            + ",InwardVatType = '" + comboInwardType.Text
                                                            + "',DiscAmt = " + textDiscAmt.Text
                                                            + ",DiscAmt1 = " + textDisc1Amt.Text
                                                            + ",InsuranceAmt = " + textInsuranceAmount.Text
                                                            + ",SpDutyName = '" + textSpDutyName.Text
                                                            + "',SpDutyAmt = " + textSpDutyAmount.Text
                                                            + ",Suppliername ='" + comboPartyName.Text.Trim()
                                                            + "',Note = '" + textNote.Text
                                                            + "',BatchNo = '" + textBatchNo.Text
                                                            + "',Deptt = '" + comboDeptt.Text
                                                            + "',BillDate = '" + dateTimeBill.Value.ToString("yyyy-MM-dd")
                                                            + "',TaxInvoice = '" + TaxInvoice
                                                            + "',FormToissue = '" + FormToIssue
                                                            + "',Typeofform = '" + TypeofForm
                                                            + "',FormNo = '" + FormNo
                                                            + "',FormDate = '" + dateForm
                                                            + "',AdditionalDuty = " + textAdditionalDuty.Text
                                                            + ",ServiceTax = " + textServiceTax.Text
                                                            + " ,BillofLadingNumber = '" + textBillofLadingNumber.Text
                                                            + "',BillofEntryNumber = '" + textBillofEntryNumber.Text
                                                            + "',FOBValue = '" + textFOBValue.Text
                                                            + "',CIFValue = '" + textCIFValue.Text
                                                            + "',ExpenseHead = '" + comboExpenseHead.Text
                                                            + "',roundoff=" + textRoundOff.Text
                                                            + ",Gate_Inward_No='" + txt_G_Inw_No.Text
                                                            + "',Gate_Inward_Date='" + dtp_G_Inw_Date.Value + "',"
                                                            + " EWayNo='" + TxtEwayNo.Text + "',EWayDt='" + dtpEway.Value + "'"
                                                            + " where Srno = '" + textStoreInwards.Text + "'"))
                                            { }
                                            //MessageBox.Show("StoreInwards " + textStoreInwards.Text + " is successfully updated");
                                        }
                                    }
                                    else //Insert new Itemcode in Storeinwards 
                                    {
                                        double StoreInwardsIndex = 0;
                                        Database.myreader = Database.GetExecuteReaderCommand("select Max(isnull(SIIndex,0)) as SIIndex from StoreInwards ");
                                        if (Database.myreader.Read())
                                            StoreInwardsIndex = Utility.SafeConvertToDouble(Database.myreader["SIIndex"].ToString());
                                        Database.myreader.Close();
                                        StoreInwardsIndex = StoreInwardsIndex + 1;
                                        if (Database.GetExecuteNonQueryCommand("insert into storeinwards values('"
                                                  + textStoreInwards.Text + "','No PO','" + dateTimePicker1.Value.ToString("yyyy-MM-dd") + "','"
                                                  + ItemName + "','" + dataGrid1[i, 0].ToString() + "',"
                                                  + GridNum(i, 4) + "," + GridNum(i, 5)
                                                  + ",'" + dataGrid1[i, 3].ToString() + "','',0,0," + StoreInwardsIndex
                                                  + ",'" + "No Subcode" + "'," + GridNum(i, 7) + "," + Amount.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                                  + ",'" + FrmMain.UserName + "'," + GridNum(i, 5)
                                                  + ",0,0,0,0,0,0,'" + dataGrid1[i, 10].ToString() + "','"
                                                  + dataGrid1[i, 9].ToString() + "'," + GridNum(i, 6)
                                                  + ",'" + comboCompanyName.Text + "'," + GridNum(i, 8)
                                                  + ",0,'','" + comboAdvanceLicense.Text + "','',0," + Utility.SafeConvertToDouble(dataGrid1[i, 11]).ToString(System.Globalization.CultureInfo.InvariantCulture) + ","
                                                + GridNum(i, 12) + ","
                                                + GridNum(i, 13) + ","
                                                + GridNum(i, 14) + ","
                                                + GridNum(i, 15) + ","
                                                + GridNum(i, 16) + ","
                                                + GridNum(i, 17) + ","
                                                + GridNum(i, 20) + ",'"
                                                + GridText(i, 21) + "'" +
                                                ")"))
                                        {

                                            if (i == ArrItemCode.Count + TotalRows - 1)
                                            {
                                                string TaxInvoice = "no";
                                                string FormToIssue = "no";
                                                string TypeofForm = "";
                                                string FormNo = "";
                                                string dateForm = "";
                                                if (checkTaxInvoice.Checked)
                                                    TaxInvoice = "yes";
                                                if (checkFormToIssue.Checked)
                                                {
                                                    FormToIssue = "yes";
                                                    TypeofForm = comboTypeofForm.Text;
                                                    FormNo = textFormNo.Text;
                                                    dateForm = dateTimeForm.Value.ToShortDateString();
                                                }
                                                if (Database.GetExecuteNonQueryCommand("update StoreInwardsPayment set Partyname = '" + comboPartyName.Text
                                                                + "',DorOfBill = '" + textDorOfBill.Text
                                                                + "',VehicalNo = '" + textVehicalNo.Text
                                                                + "',BillNo = '" + textBillNo.Text
                                                                + "',TransportName = '" + comboTransportName.Text
                                                                + "',LRNoDate = '" + textLRNoDate.Text
                                                                + "',ChallanNo = '" + textChallanNo.Text
                                                                + "',MRNO = '" + textMRNo.Text
                                                                + "',Other = '" + textOther.Text
                                                                + "',Remarks = '" + textRemarks.Text
                                                                + "',ChallanDate = '" + dateTimeChallan.Value.ToString("yyyy-MM-dd")
                                                                + "', Frieght = " + textFrieght.Text
                                                                + ",PkgFwd = " + textPkg.Text
                                                                + ",OtherChg = " + textOtherCharge.Text
                                                                + ",BillAmount = " + textBillAmount.Text
                                                                + ",ExcisePerc = " + textInwardExcisePer.Text
                                                                + ",EduCessPerc = " + textInwardEduCessPer.Text
                                                                + ",HiEduCessPerc = " + textInwardHiEduPer.Text
                                                                + ",VatPerc = " + textInwardVatPer.Text
                                                                + ",AddVatPerc= " + textInwardAddVatPer.Text
                                                                + ",ExciseAmount = " + textInwardExciseAmt.Text
                                                                + ",HiEduCessAmount =" + textInwardHiEduAmt.Text
                                                                + ",EduCessAmount = " + textInwardEduCessAmt.Text
                                                                + ",VatAmount = " + textInwardVatAmt.Text
                                                                + ",AddVatAmount = " + textInwardAddVatAmt.Text
                                                                + ",InwardVatType = '" + comboInwardType.Text
                                                                + "',DiscAmt = " + textDiscAmt.Text
                                                                + ",DiscAmt1 = " + textDisc1Amt.Text
                                                                + ",InsuranceAmt = " + textInsuranceAmount.Text
                                                                + ",SpDutyName = '" + textSpDutyName.Text
                                                                + "',SpDutyAmt = " + textSpDutyAmount.Text
                                                                + ",Suppliername ='" + comboPartyName.Text.Trim()
                                                                + "',Note = '" + textNote.Text
                                                                + "',BatchNo = '" + textBatchNo.Text
                                                                + "',Deptt = '" + comboDeptt.Text
                                                                + "',BillDate = '" + dateTimeBill.Value.ToString("yyyy-MM-dd")
                                                                + "',TaxInvoice = '" + TaxInvoice
                                                                + "',FormToissue = '" + FormToIssue
                                                                + "',Typeofform = '" + TypeofForm
                                                                + "',FormNo = '" + FormNo
                                                                + "',FormDate = '" + dateForm
                                                                + "',AdditionalDuty = " + textAdditionalDuty.Text
                                                                + ",ServiceTax = " + textServiceTax.Text
                                                                + " ,BillofLadingNumber = '" + textBillofLadingNumber.Text
                                                                + "',BillofEntryNumber = '" + textBillofEntryNumber.Text
                                                                + "',FOBValue = '" + textFOBValue.Text
                                                                + "',CIFValue = '" + textCIFValue.Text
                                                                + "',ExpenseHead = '" + comboExpenseHead.Text
                                                                + "',roundoff=" + textRoundOff.Text
                                                                + ",Gate_Inward_No='" + txt_G_Inw_No.Text
                                                                + "',Gate_Inward_Date='" + dtp_G_Inw_Date.Value + "',"
                                                                + " EWayNo='" + TxtEwayNo.Text + "',EWayDt='" + dtpEway.Value + "'"
                                                                + " where Srno = '" + textStoreInwards.Text + "'"))
                                                { }
                                                // MessageBox.Show("StoreInwards " + textStoreInwards.Text + " is successfully updated");
                                            }
                                        }
                                    }



                                    Database.CommitTransaction();
                                    Database.Closeconnection();
                                    blnTran = false;
                                    if (comboSubCategory.Text.ToLower() == "self")
                                    {
                                        #region Open Job Inwards for Challan 5A in Despatch
                                    Challan:
                                        if (Database.OpenConnection(Utility.MaterialConnectionString))
                                        {
                                            string challno = (string)Database.GetExecuteNonQueryCommand_retrun("select distinct top 1 srno  from Challan5AInward where companyname='" +
                                            comboCompanyName.Text + "' and InwardNo='" + textStoreInwards.Text + "' ");
                                            if (challno.Length > 0)
                                            {
                                                frmChallan5A_Inwards frm = new frmChallan5A_Inwards(challno); //
                                                frm.ShowDialog();
                                                if (frm.JobWRKNo.Length == 0)
                                                {
                                                    FrmMain.IsUpdateJobWork = true;
                                                    MessageBox.Show("Consumption is not done for this Job work Challan against Inward No :" + textStoreInwards.Text, "Store Inwards");
                                                    goto Challan;
                                                }
                                            }
                                        }
                                        #endregion
                                    }
                                    Utility.UserInformation("Update ", "Inwards No is Updated for this Inwards " + textStoreInwards.Text);
                                    MessageBox.Show("StoreInwards " + textStoreInwards.Text + " is successfully updated");

                                }
                            }
                            //DebitNote(textStoreInwards.Text, 1);

                        }
                        catch (Exception ex)
                        {
                            if (blnTran)
                                Database.RollBackTransaction();
                            ErrorMessageBox.Show(ex);
                        }
                        clear();
                    }
                }
                else
                    MessageBox.Show("Pl mention Party Name in Vendor Master");
            }
        }

        private void btnCancel_Click(object sender, EventArgs e)
        {
            this.Close();
        }


        private void comboCompanyName_SelectedIndexChanged(object sender, EventArgs e)
        {
            LoadMRNGodownList(); // MRN-GODOWN
            mmCommonFunction.LoadVendorUnlock(comboPartyName, comboCompanyName.Text, dateTimePicker1.Value);
            GetItemDesc();
        }

        private void dataGrid1_CurrentCellChanged(object sender, EventArgs e)
        {
            try
            {

                if (!IsClear)
                {
                    if (dataGrid1.CurrentRowIndex == -1) return;

                    string itemdesc = dataGrid1[dataGrid1.CurrentRowIndex, 0].ToString();
                    if (itemdesc.Length == 0) return;
                    DataTable dttemp = new DataTable();
                    dtitemlist.DefaultView.RowFilter = "ItemName='" + itemdesc + "'";
                    dttemp = dtitemlist.DefaultView.ToTable();
                    if (dttemp.Rows.Count > 0)
                    {
                        ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["ItemCode"] = dttemp.Rows[0]["Itemcode"].ToString();
                        ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["ItemDesc"] = dttemp.Rows[0]["ItemName"].ToString();
                        ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["Unit"] = dttemp.Rows[0]["unit"].ToString();
                        ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["HSNCODE"] = dttemp.Rows[0]["HSNCODE"].ToString(); //ADDED COLUMN IN TABLE 
                    }
                    else
                    {
                        dtitemlist.DefaultView.RowFilter = "Itemcode='" + itemdesc + "'";
                        dttemp = dtitemlist.DefaultView.ToTable();
                        if (dttemp.Rows.Count > 0)
                        {
                            ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["ItemCode"] = dttemp.Rows[0]["Itemcode"].ToString();
                            ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["ItemDesc"] = dttemp.Rows[0]["ItemName"].ToString();
                            ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["Unit"] = dttemp.Rows[0]["unit"].ToString();
                            ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["HSNCODE"] = dttemp.Rows[0]["HSNCODE"].ToString();//ADDED COLUMN IN TABLE 
                        }
                    }
                    for (int j = 5; j <= 7; j++)
                    {
                        if (dataGrid1[dataGrid1.CurrentRowIndex, j].ToString() == "")
                            dataGrid1[dataGrid1.CurrentRowIndex, j] = "0";
                    }
                    double RecdQty = Convert.ToDouble(dataGrid1[dataGrid1.CurrentRowIndex, 6].ToString());
                    double Rate = Convert.ToDouble(dataGrid1[dataGrid1.CurrentRowIndex, 7].ToString());
                    double TotalRate = Rate * RecdQty;
                    dataGrid1[dataGrid1.CurrentRowIndex, 8] = TotalRate.ToString();

                    //for (int j = 5; j <= 7; j++)
                    //{
                    //    if (dataGrid1[dataGrid1.CurrentRowIndex, j].ToString() == "0")
                    //        dataGrid1[dataGrid1.CurrentRowIndex, j] = "";
                    //}
                }
            }
            catch (Exception ex)
            {
                ErrorMessageBox.Show(ex);
            }
        }

        private void toolStripButton1_Click(object sender, EventArgs e)
        {
            TabClass.OpenForm(new frmPrintStoreInwards());
        }

        private void toolStripButton2_Click(object sender, EventArgs e)
        {
            TabClass.OpenForm(new frmPrintMRN());
        }

        private void toolStripButton2_Click_1(object sender, EventArgs e)
        {
            TabClass.OpenForm(new frmPrintMRN());
        }

        private void comboPartyName_SelectedIndexChanged(object sender, EventArgs e)
        {

            try
            {
                lblgstin.Tag = "";
                textSupplierName.Text = comboPartyName.Text;
                if (textSupplierName.Text.Length < 2) return;
                using (System.Data.SqlClient.SqlConnection conn = new System.Data.SqlClient.SqlConnection(Utility.MaterialConnectionString))
                {
                    conn.Open();
                    string strsql = "Select NewGSTNo from vendor where firmname='" + comboPartyName.Text + "'";
                    System.Data.SqlClient.SqlCommand command = new System.Data.SqlClient.SqlCommand(strsql, conn);
                    System.Data.SqlClient.SqlDataReader reader = command.ExecuteReader();
                    lblgstin.Text = "";
                    if (reader.Read())
                    {
                        string gstin = Convert.ToString(reader[0]);
                        lblgstin.Text = "GSTIN: " + gstin;
                        lblgstin.Tag = gstin;
                    }
                }

            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }

        }

        private void button2_Click(object sender, EventArgs e)
        {
            try
            {
                Cursor = Cursors.WaitCursor;
                comboPartyName.Items.Clear();
                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    string strsql = ("select firmname from Vendor where isnull(IsClosed,0)=0 order by firmname");
                    mmCommonFunction.Loadcombo(comboPartyName, strsql, Utility.MaterialConnectionString);
                }
                GetItemDesc();
            }
            catch (Exception ex)
            {
                ErrorMessageBox.Show(ex);
            }
            finally
            {
                Cursor = Cursors.Arrow;
            }
        }

        private void lvTextFile_SelectedIndexChanged(object sender, EventArgs e)
        {
            dataGrid1[dataGrid1.CurrentRowIndex, 2] = lvTextFile.FocusedItem.SubItems[0].Text;
            cboItemName.Text = lvTextFile.FocusedItem.SubItems[0].Text;
            ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["ItemDesc"] = cboItemName.Text;
            ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["ItemCode"] = GetItemCode();
            ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["Unit"] = GetItemUnit();
        }


        private void comboInwardVatType_SelectedIndexChanged(object sender, EventArgs e)
        {
            comboInwardType.SelectedIndex = comboInwardTypeAmt.SelectedIndex;
        }

        private void comboInwardType_SelectedIndexChanged(object sender, EventArgs e)
        {
            comboInwardTypeAmt.SelectedIndex = comboInwardType.SelectedIndex;
        }

        private void btnDelete_Click(object sender, EventArgs e)
        {
            ArmRollPass("delete");
            bool tran = false;
            try
            {
                if (!mmCommonFunction.IsMSMEValidate(comboPartyName.Text))
                {
                    MessageBox.Show("Please Update MSME Option in Vendor Master");
                    return;
                }

                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    #region Check Jobwork Challan for this invoice
                    int Rec = Convert.ToInt32(Database.GetExecuteNonQueryCommand_retrun("select count(*) from Challan5AInward where companyname='" +
                         comboCompanyName.Text + "' and InwardNo='" + textStoreInwards.Text + "' "));
                    if (Rec > 0)
                    {
                        DialogResult dr = MessageBox.Show("Job Work Challan found with this MRN.\nJob Challan Qty will also be delete.\nStill you wants to Delete? " + Prefix, "Store Inwards",
                                                                            MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                        if (dr.CompareTo(DialogResult.No) == 0)
                        {
                            return;
                        }
                    }
                    Database.BeginTransaction();
                    tran = true;
                    #region Check Jobwork Challan for this invoice

                    if (Rec > 0)
                    {
                        double DiffrenceAcceptedQty = 0;

                        DataTable DtDelete = Database.GetDataTable("select StoreInwards.srno,ChallanSubCode,Challan5AInward.Srno as JobInwrdSrno,Challan5AInward.AcceptedQty from StoreInwards inner join Challan5AInward on StoreInwards.SrNo=Challan5AInward.InwardNo where InwardNo = '"
                            + textStoreInwards.Text + "'");
                        for (int i = 0; i <= DtDelete.Rows.Count - 1; i++)
                        {
                            DiffrenceAcceptedQty = Convert.ToDouble(DtDelete.Rows[i]["AcceptedQty"].ToString());
                            string challansubcode = DtDelete.Rows[i]["ChallanSubCode"].ToString();
                            string JobInwrdSrno = DtDelete.Rows[i]["JobInwrdSrno"].ToString();

                            Database.GetExecuteNonQueryCommand("UPDATE Despatch..ChallanItem SET PendingQty=PendingQty + " + DiffrenceAcceptedQty
                                + " WHERE (Code+'/'+LTRIM(STR(SubCode))='" + challansubcode + "')");
                            Database.GetExecuteNonQueryCommand("insert into Challan5AInwarddelete(companyname,sysdate,SrNO,yr,BuyerName,BuyerAddress,CombineChallanNo,totalQty,transportername,vehicalno,natureOfProcess,transId,Mrno,DescOfGoods,Unit,OrderQty,AcceptedQty,Remarks,ChallanSubCode,InwardNo) select companyname,sysdate,SrNO,yr,BuyerName,BuyerAddress,CombineChallanNo,totalQty,transportername,vehicalno,natureOfProcess,transId,Mrno,DescOfGoods,Unit,OrderQty,AcceptedQty,Remarks,ChallanSubCode,InwardNo from Challan5AInward WHERE SrNo='"
                                + JobInwrdSrno + "' and ChallanSubCode='" + challansubcode + "'");
                            string query = "Delete from  MaterialProcessing..Challan5AInward WHERE SrNo='" + JobInwrdSrno + "' and ChallanSubCode='" + challansubcode + "'";
                            Database.GetExecuteNonQueryCommand(query);
                            Database.OpenConnection(Utility.MaterialConnectionString);
                        }

                        //Database.myreader = Database.GetExecuteReaderCommand("select StoreInwards.srno,ChallanSubCode,Challan5AInward.Srno as JobInwrdSrno,StoreInwards.AcceptedQty from StoreInwards inner join Challan5AInward on StoreInwards.SrNo=Challan5AInward.InwardNo where InwardNo = '"
                        //    + comboInwards.Text + "'");
                        //while (Database.myreader.Read())
                        //{
                        //    DiffrenceAcceptedQty = Convert.ToDouble(Database.myreader["AcceptedQty"].ToString());
                        //    string challansubcode = Database.myreader["ChallanSubCode"].ToString();
                        //    string JobInwrdSrno = Database.myreader["JobInwrdSrno"].ToString();

                        //    Database.GetExecuteNonQueryCommand("UPDATE Despatch..ChallanItem SET PendingQty=PendingQty + " + DiffrenceAcceptedQty
                        //        + " WHERE (Code+'/'+LTRIM(STR(SubCode))='" + challansubcode + "')");
                        //    Database.GetExecuteNonQueryCommand("insert into Challan5AInwarddelete(companyname,sysdate,SrNO,yr,BuyerName,BuyerAddress,CombineChallanNo,totalQty,transportername,vehicalno,natureOfProcess,transId,Mrno,DescOfGoods,Unit,OrderQty,AcceptedQty,Remarks,ChallanSubCode,InwardNo) select companyname,sysdate,SrNO,yr,BuyerName,BuyerAddress,CombineChallanNo,totalQty,transportername,vehicalno,natureOfProcess,transId,Mrno,DescOfGoods,Unit,OrderQty,AcceptedQty,Remarks,ChallanSubCode,InwardNo from Challan5AInward WHERE SrNo='"
                        //        + JobInwrdSrno + "' and ChallanSubCode='" + challansubcode + "'");
                        //    string query = "Delete from  MaterialProcessing..Challan5AInward WHERE SrNo='" + JobInwrdSrno + "' and ChallanSubCode='" + challansubcode + "'";
                        //    Database.GetExecuteNonQueryCommand(query);
                        //    Database.OpenConnection(Utility.MaterialConnectionString);
                        //}
                        Database.myreader.Close();
                    }
                    #endregion


                    //for (int i = 0; i < ArrItemCode.Count; i++)
                    //{
                    //    //double DiffrenceAcceptedQty = 0;
                    //    //Database.myreader = Database.GetExecuteReaderCommand("select StoreInwards.srno,ChallanSubCode,Challan5AInward.Srno as JobInwrdSrno,StoreInwards.AcceptedQty from StoreInwards inner join Challan5AInward on " +
                    //    //    " StoreInwards.SrNo=Challan5AInward.InwardNo where Challan5AInward.InwardNo = '" + textStoreInwards.Text + "'");
                    //    //while (Database.myreader.Read())
                    //    //{
                    //    //    DiffrenceAcceptedQty = Convert.ToDouble(Database.myreader["AcceptedQty"].ToString());
                    //    //    string challansubcode = Database.myreader["ChallanSubCode"].ToString();
                    //    //    string JobInwrdSrno = Database.myreader["JobInwrdSrno"].ToString();
                    //    //    Database.GetExecuteNonQueryCommand("UPDATE Despatch..ChallanItem SET PendingQty=PendingQty + " + DiffrenceAcceptedQty
                    //    //        + " WHERE (Code+'/'+LTRIM(STR(SubCode))='" + challansubcode + "')");
                    //    //    Database.GetExecuteNonQueryCommand("insert into Challan5AInwarddelete(companyname,sysdate,SrNO,yr,BuyerName,BuyerAddress,CombineChallanNo,totalQty,transportername,vehicalno,natureOfProcess,transId,Mrno,DescOfGoods,Unit,OrderQty,AcceptedQty,Remarks,ChallanSubCode,InwardNo) select companyname,sysdate,SrNO,yr,BuyerName,BuyerAddress,CombineChallanNo,totalQty,transportername,vehicalno,natureOfProcess,transId,Mrno,DescOfGoods,Unit,OrderQty,AcceptedQty,Remarks,ChallanSubCode,InwardNo from Challan5AInward WHERE SrNo='"
                    //    //        + JobInwrdSrno + "' and ChallanSubCode='" + challansubcode + "'");
                    //    //    string query = "Delete from  Challan5AInward WHERE SrNo='" + JobInwrdSrno + "' and ChallanSubCode='" + challansubcode + "'";
                    //    //    Database.GetExecuteNonQueryCommand(query); 
                    //    //}
                    //    //Database.myreader.Close();
                    //}
                    #endregion
                    //Database.BeginTransaction();
                    tran = true;
                    for (int i = 0; i < ArrItemCode.Count; i++)
                    {
                        double StockInHand = 0;
                        double DiffrenceChallanQty = 0;
                        double DiffrenceRecdQty = 0;
                        double DiffrenceAcceptedQty = 0;
                        Database.myreader = Database.GetExecuteReaderCommand("select * from StoreInwards where SIIndex = '"
                            + ArrItemCode[i].ToString() + "'");
                        if (Database.myreader.Read())
                        {
                            DiffrenceChallanQty = 0 - Convert.ToDouble(Database.myreader["ChallanQty"].ToString());
                            DiffrenceRecdQty = 0 - Convert.ToDouble(Database.myreader["RecdQty"].ToString());
                            DiffrenceAcceptedQty = 0 - Convert.ToDouble(Database.myreader["AcceptedQty"].ToString());
                        }
                        Database.myreader.Close();
                        StockInHand = GetStock_Item(dataGrid1[i, 0].ToString());
                        StockInHand = StockInHand + DiffrenceAcceptedQty;
                        PostMRNAbsolute(dataGrid1[i, 0].ToString(), StockInHand, DiffrenceAcceptedQty, LineGodownAt(i)); // MRN-GODOWN
                        //Update value in Purchase Order

                    }


                    Database.GetExecuteNonQueryCommand("delete from storeinwards where srno = '" + textStoreInwards.Text + "'");
                    Database.GetExecuteNonQueryCommand("delete from storeinwardspayment where srno = '" + textStoreInwards.Text + "'");
                    Database.CommitTransaction();
                    tran = false;
                    Database.Closeconnection();
                    MessageBox.Show("Inwards No " + textStoreInwards.Text + " is deleted successfully");
                }
                Utility.UserInformation("Delete", "Inwards No " + textStoreInwards.Text + " is deleted");
                clear();
            }
            catch (Exception ex)
            {
                if (tran)
                    Database.RollBackTransaction();
                ErrorMessageBox.Show(ex);
            }
        }
        private void textNoofRows_KeyUp(object sender, KeyEventArgs e)
        {

        }

        private void checkFormToIssue_CheckedChanged(object sender, EventArgs e)
        {
            if (checkFormToIssue.Checked)
                groupFormtoissue.Visible = true;
            else
                groupFormtoissue.Visible = false;
        }

        private void comboCategory_SelectedIndexChanged(object sender, EventArgs e)
        {
            comboSubCategory.Items.Clear();
            comboSubCategory.Text = "";
            using (System.Data.SqlClient.SqlConnection conn = new System.Data.SqlClient.SqlConnection(Utility.MaterialConnectionString))
            {
                conn.Open();
                string strsql = ("select distinct(subcategory) from categorymaster where category = '" +
                    comboCategory.Text + "' order by subcategory");
                System.Data.SqlClient.SqlCommand command = new System.Data.SqlClient.SqlCommand(strsql, conn);
                System.Data.SqlClient.SqlDataReader reader = command.ExecuteReader();
                while (reader.Read())
                {
                    comboSubCategory.Items.Add(reader[0].ToString());
                }
            }
            if (comboSubCategory.Items.Count > 0)
                comboSubCategory.SelectedIndex = 0;

        }

        private void comboSubCategory_SelectedIndexChanged(object sender, EventArgs e)
        {
            comboReportType.Items.Clear();
            comboReportType.Text = "";
            using (System.Data.SqlClient.SqlConnection conn = new System.Data.SqlClient.SqlConnection(Utility.MaterialConnectionString))
            {
                conn.Open();
                string strsql = "select Reporttype from Categorymaster where subcategory = '"
                + comboSubCategory.Text + "' and category = '" + comboCategory.Text + "' ";
                System.Data.SqlClient.SqlCommand command = new System.Data.SqlClient.SqlCommand(strsql, conn);
                System.Data.SqlClient.SqlDataReader reader = command.ExecuteReader();
                while (reader.Read())
                {
                    comboReportType.Items.Add(reader[0].ToString());
                }
            }
            if (comboReportType.Items.Count > 0)
                comboReportType.SelectedIndex = 0;
        }

        private void dateTimePicker1_ValueChanged(object sender, EventArgs e)
        {
            try
            {
                mmCommonFunction.LoadVendorUnlock(comboPartyName, comboCompanyName.Text, dateTimePicker1.Value);
                if (btnUpdate.Enabled)
                {
                }
                else
                {
                    DateTime dt = dateTimePicker1.Value;
                    comboYear.Text = Utility.YRfromDate(dt);
                }
            }
            catch (Exception ex)
            {
                ErrorMessageBox.Show(ex);
            }
        }

        private void BtnDiff_Click(object sender, EventArgs e)
        {

        }
        /// <summary>
        /// MM_SI : Store Inwards  tsbtnAttachment
        /// </summary> 
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void tsbtnAttachment_Click(object sender, EventArgs e)
        {
            if (this.textStoreInwards.Text.Length > 0)
            {
                Tools.DMSManager.OpenReference("MM_SI", string.Format("{0}/{1}/MM_SI/{2}",
                    AccountCommonFunction.GetCompanyCode(this.comboCompanyName.Text),
                    this.comboYear.Text,
                    this.textStoreInwards.Text
                    ));
            }
        }
        private void diff()
        {

            double diffamount = 0;
            double itemamount = 0;
            if (TotalItemCount == 0)
                TotalItemCount = ArrItemCode.Count;
            IsDiff = false;
            IsAllCkeck = false;


            if (Database.OpenConnection(Utility.MaterialConnectionString))
            {
                for (int i = 0; i < TotalRows; i++)
                {
                    if (dataGrid1[i, 0].ToString() != "")
                    {
                        // string PurchaseCodeNo = "";

                        double TotalRates = 0;
                        double DiscAmt = 0;
                        ArrayList ArrDiscAmt = new ArrayList();
                        for (int j = 0; j < TotalRows; j++)
                        {
                            DiscAmt = 0;
                            TotalRates += ((Convert.ToDouble(dataGrid1[j, 7])) * Convert.ToDouble(dataGrid1[j, 6]));
                        }
                        double TotalRate = 0;
                        //DiscAmt = 0;

                        double BillAmount = Convert.ToDouble(textBillAmount.Text);
                        BillAmount = BillAmount - Convert.ToDouble(textInwardExciseAmt.Text)
                            - Convert.ToDouble(textInwardEduCessAmt.Text)
                            - Convert.ToDouble(textInwardHiEduAmt.Text)
                            - Convert.ToDouble(textAdditionalDuty.Text);

                        string ReturnApplicable = "";
                        string CSTReturnApplicable = "";
                        Database.myreader = Database.GetExecuteReaderCommand("select returnapplicable,cstreturnapplicable from factoryinfo where name = '"
                         + comboCompanyName.Text + "'");
                        if (Database.myreader.Read())
                        {
                            ReturnApplicable = Database.myreader[0].ToString();
                            CSTReturnApplicable = Database.myreader[1].ToString();
                        }
                        Database.myreader.Close();

                        if (ReturnApplicable == "VAT" && ReturnApplicable == comboInwardTypeAmt.Text)
                            BillAmount = BillAmount - Convert.ToDouble(textInwardVatAmt.Text)
                              - Convert.ToDouble(textInwardAddVatAmt.Text);
                        else if (CSTReturnApplicable == "CST" && CSTReturnApplicable == comboInwardTypeAmt.Text)
                            BillAmount = BillAmount - Convert.ToDouble(textInwardVatAmt.Text);

                        TotalRate = (BillAmount
                                      * (Convert.ToDouble(dataGrid1[i, 13].ToString()))) / TotalRates;
                        itemamount = itemamount + ((Convert.ToDouble(dataGrid1[i, 13]) - DiscAmt) * Convert.ToDouble(dataGrid1[i, 9])) +
                             Utility.SafeConvertToDouble(dataGrid1[i, 19]) + Utility.SafeConvertToDouble(dataGrid1[i, 21]) +
                                    Utility.SafeConvertToDouble(dataGrid1[i, 23]);
                    }
                }

                diffamount = Math.Round(Convert.ToDouble(textBillAmount.Text) - (Convert.ToDouble(textFrieght.Text) + itemamount
                + Convert.ToDouble(textPkg.Text) + Convert.ToDouble(textOtherCharge.Text)
                + Convert.ToDouble(textInwardExciseAmt.Text)
                + Convert.ToDouble(textInwardHiEduAmt.Text) + Convert.ToDouble(textInwardEduCessAmt.Text)
                + Convert.ToDouble(textInwardVatAmt.Text) + Convert.ToDouble(textInwardAddVatAmt.Text)
                + Convert.ToDouble(textInsuranceAmount.Text) + Convert.ToDouble(textSpDutyAmount.Text)
                + Convert.ToDouble(textAdditionalDuty.Text) + Convert.ToDouble(textServiceTax.Text))
                + Convert.ToDouble(textDiscAmt.Text) + Convert.ToDouble(textDisc1Amt.Text), 2);

                if (diffamount > -1)
                    IsDiff = true;
                else
                    IsDiff = false;

                MessageBox.Show("Difference Amount is :  " + diffamount);

            }
        }
        private void BtnDiffAmount_Click(object sender, EventArgs e)
        {
            try
            {
                //diff();
            }
            catch (Exception ex)
            {
                ErrorMessageBox.Show(ex);
            }
        }

        private void btnPurchaseref_Click(object sender, EventArgs e)
        {

        }

        private void loadJobWorkAnxx()
        {
            try
            {
                checkedListBox1.Items.Clear();
                checkedListBox1.Text = "";
                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    if (comboSubCategory.Text.ToUpper() == "SELF")
                    {
                        string strsql = "";
                        //check with GSTIN for both company and vendor
                        string companyGSTIN = Convert.ToString(Database.GetExecuteNonQueryCommand_retrun("Select NewGSTNo from FactoryInfo where name='" + comboCompanyName.Text + "'"));
                        if (companyGSTIN.ToUpper() == lblgstin.Tag.ToString().ToUpper())
                        {
                            //strsql = "SELECT distinct ChallanNo FROM Despatch.dbo.Challan5A WITH (NOLOCK) WHERE "
                            //  + "   Challan5A.CompanyName = '" + comboCompanyName.Text + "' and challanno in (select code from Despatch.dbo.challanitem WITH (NOLOCK) where pendingqty > 0 ) and " +
                            //  " CompNam in (select buyername from Despatch.dbo.ConsolidatedBuyer inner join FactoryInfo on name=companyname where FactoryInfo.SrNo in " +
                            //  " (select InternalVendor.actualCompanyId from InternalVendor where FirmName='" + comboPartyName.Text + "'))";

                            strsql = "SELECT distinct ChallanNo,sum(pendingqty) as pendingqty FROM Despatch.dbo.Vw_Challan5A Challan5A WITH (NOLOCK) WHERE "
                            + "   Challan5A.CompanyName = '" + comboCompanyName.Text + "' and pendingqty > 0  and " +
                            " CompNam in ( select FirmName from InternalVendor where actualCompanyId in " +
                            " (select InternalVendor.actualCompanyId from InternalVendor where FirmName='" + comboPartyName.Text + "')) group by ChallanNo";

                        }
                        else
                        {
                            //string strsql = "SELECT distinct ChallanNo FROM Despatch.dbo.Challan5A WITH (NOLOCK) WHERE CompNam in (" +
                            //    "select companyname from Despatch.dbo.companymaster WITH(NOLOCK) where  ( companyname = '" + comboPartyName.Text + "' or NEWGSTNO='" + lblgstin.Tag
                            //    + "')) and Challan5A.CompanyName = '" + comboCompanyName.Text + "' and challanno in (select code from Despatch.dbo.challanitem WITH (NOLOCK) where pendingqty > 0 )";
                            strsql = "SELECT distinct ChallanNo,sum(pendingqty) as pendingqty FROM Despatch.dbo.Vw_Challan5A WITH (NOLOCK) WHERE "
                            + "   Vw_Challan5A.CompanyName = '" + comboCompanyName.Text + "' and pendingqty > 0  and " +
                            " Vw_Challan5A.NewGSTNo='" + lblgstin.Tag.ToString() + "' group by ChallanNo";

                        }
                        Database.myreader = Database.GetExecuteReaderCommand(strsql);
                        while (Database.myreader.Read())
                        {
                            string Jbwon = Database.myreader[0].ToString() + " (" + Database.myreader[1].ToString() + ")";
                            checkedListBox1.Items.Add(Jbwon);
                        }
                        Database.myreader.Close();

                    }
                    else
                    {

                        // V.* ,cast(v.ItemQty as float) - cast(isnull(M.AcceptedQty,0) as  float) PendingQty
                        string strsql = "select distinct ChallanNo from Despatch.dbo.Vw_Challan5A V left join StoreInwards M on M.PONo='No PO' and M.storecode =cast( V.ChallanNo as varchar) and M.IndentSubCode=cast(v.SubCode as varchar) inner join InternalVendor I on I.FirmName=v.CompNam inner join FactoryInfo F on   I.actualCompanyId= F.SrNo inner join FactoryInfo F1 on   f1.Name=v.CompanyName " +
                            " where f.Name ='" + comboCompanyName.Text + "' and cast(v.ItemQty as float) - cast(isnull(M.AcceptedQty,0) as  float)  >0 and v.Yr='"
                            + frmDefaultVale.Year + "' and f1.SrNo in (select actualCompanyId from InternalVendor where FirmName='" + comboPartyName.Text + "')";
                        Database.myreader = Database.GetExecuteReaderCommand(strsql);
                        while (Database.myreader.Read())
                            checkedListBox1.Items.Add(Database.myreader["ChallanNo"].ToString());
                        Database.myreader.Close();
                    }
                    Database.Closeconnection();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private void checkedListBox1_SelectedIndexChanged(object sender, EventArgs e)
        {

            try
            {
                string challanno = "";
                string Remarks = "";
                textBatchNo.Enabled = true;
                if (comboSubCategory.Text.ToUpper() == "SELF")
                {
                    for (int i = 0; i < checkedListBox1.CheckedItems.Count; i++)
                    {
                        string[] ch = checkedListBox1.CheckedItems[i].ToString().Split('(');
                        string chno = ch[0].Trim();
                        challanno += "," + chno;// checkedListBox1.CheckedItems[i].ToString();
                        if (Database.OpenConnection(Utility.DespacthConnectionString))
                        {
                            string stremarks = Database.GetExecuteNonQueryCommand_retrun("select isnull(FGCommodity,'') from Despatch.dbo.Challan5A a where  a.ChallanNo='" +
                                chno + "'").ToString();
                            if (!Remarks.Contains(stremarks))
                                Remarks += Database.GetExecuteNonQueryCommand_retrun("select FGCommodity from Despatch.dbo.Challan5A a where  a.ChallanNo='" +
                                    chno + "'") + ",";
                            Database.Closeconnection();
                        }
                    }
                    if (challanno.Length > 0)
                    {
                        textBatchNo.Text = challanno.Substring(1, challanno.Length - 1);
                        textBatchNo.Enabled = false;
                    }
                    if (Remarks.Length > 0)
                        textRemarks.Text = Remarks;

                    if (checkedListBox1.CheckedItems.Count == 0)
                        textBatchNo.Text = "";

                    comboCategory.Enabled = false; //01.May.2021
                    comboReportType.Enabled = false;//01.May.2021
                    comboSubCategory.Enabled = false;//01.May.2021

                    return;
                }

                int count = 0;
                dt.Rows.Clear();
                using (System.Data.SqlClient.SqlConnection conn = new System.Data.SqlClient.SqlConnection(Utility.MaterialConnectionString))
                {
                    conn.Open();
                    for (int i = 0; i < checkedListBox1.CheckedItems.Count; i++)
                    {

                        challanno += "," + checkedListBox1.CheckedItems[i].ToString();

                        // V.* ,cast(v.ItemQty as float) - cast(isnull(M.AcceptedQty,0) as  float) PendingQty
                        //string strsql = "select ChallanNo,V.Identification, V.SubCode,cast(v.ItemQty as float) - cast(isnull(M.AcceptedQty,0) as  float) as PendingQty,V.CGSTrate,V.CGSTAmt,V.SGSTrate,V.SGSTAmt,V.IGSTrate,V.IGSTAmt,v.VehicalNo,v.LRDate,v.LRNo,v.TransportName,( select top 1 I.FirmName from InternalVendor I inner join Vendor Vn on Vn.FirmName=I.FirmName where I.actualCompanyId= F.SrNo) Party from Despatch.dbo.Vw_Challan5A V left join StoreInwards M on M.PONo='No PO' and M.storecode = V.ChallanNo and M.IndentSubCode=cast(v.SubCode as varchar) inner join FactoryInfo F on F.Name=v.CompanyName " +
                        //            " where V.CompNam='" + comboCompanyName.Text + "' and ChallanNo='" + checkedListBox1.CheckedItems[i].ToString()
                        //            + "' and cast(v.ItemQty as float) - cast(isnull(M.AcceptedQty,0) as  float)  >0 order by v.SubCode asc";
                        //Database.myreader = Database.GetExecuteReaderCommand(strsql);
                        string strsql = "select ChallanNo,V.Identification, V.SubCode,cast(v.ItemQty as float) - cast(isnull(M.AcceptedQty,0) as  float) as PendingQty,V.CGSTrate,V.CGSTAmt,V.SGSTrate,V.SGSTAmt,V.IGSTrate,V.IGSTAmt,v.VehicalNo,v.LRDate,v.LRNo,v.TransportName, (select top 1 InternalVendor.FirmName from InternalVendor inner join Vendor on Vendor.FirmName=InternalVendor.FirmName where InternalVendor.FirmName=v.CompanyName ) Party,isnull(V.ItemCode ,'') as ItemCode,V.TariffClasss  from Despatch.dbo.Vw_Challan5A V left join StoreInwards M on M.PONo='No PO' and M.storecode = V.ChallanNo and M.IndentSubCode=cast(v.SubCode as varchar) inner join InternalVendor I on I.FirmName=v.CompNam inner join FactoryInfo F on   I.actualCompanyId= F.SrNo " +
                        " where f.Name ='" + comboCompanyName.Text + "' and cast(v.ItemQty as float) - cast(isnull(M.AcceptedQty,0) as  float)  >0  and ChallanNo='" + checkedListBox1.CheckedItems[i].ToString() + "'";

                        System.Data.SqlClient.SqlCommand command = new System.Data.SqlClient.SqlCommand(strsql, conn);

                        System.Data.SqlClient.SqlDataReader reader = command.ExecuteReader();
                        DataTable dttemp = new DataTable();
                        while (reader.Read())
                        {

                            DataRow dr;
                            dr = dt.NewRow();
                            //cboItemName.Text = reader["Identification"].ToString();
                            if (reader["ItemCode"].ToString() == "")
                            {
                                dtitemlist.DefaultView.RowFilter = "ItemName='" + reader["Identification"].ToString() + "'";
                                dttemp = dtitemlist.DefaultView.ToTable();
                                if (dttemp.Rows.Count > 0)
                                {
                                    dr[0] = dttemp.Rows[0]["Itemcode"].ToString();
                                    dr[1] = dttemp.Rows[0]["ItemName"].ToString();
                                    dr[2] = dttemp.Rows[0]["unit"].ToString();
                                }
                            }
                            else
                            {
                                dtitemlist.DefaultView.RowFilter = "Itemcode='" + reader["ItemCode"].ToString() + "'";
                                dttemp = dtitemlist.DefaultView.ToTable();
                                if (dttemp.Rows.Count > 0)
                                {
                                    dr[0] = dttemp.Rows[0]["Itemcode"].ToString();
                                    dr[1] = dttemp.Rows[0]["ItemName"].ToString();
                                    dr[2] = dttemp.Rows[0]["unit"].ToString();
                                }
                                else
                                {
                                    dr[1] = reader["Identification"].ToString();
                                    dr[0] = GetItemCode(reader["Identification"].ToString());
                                    dr[2] = GetItemUnit();
                                }
                            }
                            dr[3] = reader["PendingQty"].ToString();
                            dr[4] = reader["PendingQty"].ToString();
                            dr[5] = reader["PendingQty"].ToString();
                            dr[6] = 0;
                            dr[7] = 0;
                            dr[8] = "";
                            dr[9] = "";
                            dr[10] = reader["PendingQty"].ToString();
                            dr[11] = Utility.SafeConvertToDouble(reader["CGSTrate"].ToString());
                            dr[12] = Utility.SafeConvertToDouble(reader["CGSTAmt"].ToString());
                            dr[13] = Utility.SafeConvertToDouble(reader["SGSTrate"].ToString());
                            dr[14] = Utility.SafeConvertToDouble(reader["SGSTAmt"].ToString());
                            dr[15] = Utility.SafeConvertToDouble(reader["IGSTrate"].ToString());
                            dr[16] = Utility.SafeConvertToDouble(reader["IGSTAmt"].ToString());
                            dr[17] = reader["SubCode"].ToString();
                            dr[18] = checkedListBox1.CheckedItems[i].ToString();

                            dr[19] = (dr[2].ToString().ToLower() == "kgs" ? reader["PendingQty"].ToString() : "");
                            dr[20] = reader["TariffClasss"].ToString();
                            dt.Rows.Add(dr);
                            count = count + 1;
                            textVehicalNo.Text = reader["VehicalNo"].ToString();
                            comboPartyName.Text = reader["Party"].ToString();
                            textLRNoDate.Text = reader["LRNo"].ToString() + " " + Convert.ToDateTime(reader["LRDate"]).ToString("dd-MM-yyyy");
                            if (Convert.ToString(reader["TransportName"]) == "")
                                comboTransportName.Text = "by Truck";
                            else
                                comboTransportName.Text = reader["TransportName"].ToString();
                            comboCategory.Text = "JOB IN";
                            comboReportType.Text = "JOB IN";
                            comboSubCategory.Text = "OTHER";

                            comboCategory.Enabled = false; //01.May.2021
                            comboReportType.Enabled = false;//01.May.2021
                            comboSubCategory.Enabled = false;//01.May.2021

                        }
                        reader.Close();
                    }
                }
                if (count == 0)
                    textNoofRows.Text = "5";
                else
                    textNoofRows.Text = count.ToString();

                dataGrid1.DataMember = "myDT";
                dataGrid1.DataSource = ds;
                Database.myreader.Close();
                TotalRows = count;
                if (count > 0)
                    textNoofRows.Enabled = false;
                else
                    textNoofRows.Enabled = true;
                if (challanno.Length > 0)
                    textBatchNo.Text = challanno.Substring(1, challanno.Length - 1);
                Database.Closeconnection();
            }
            catch (Exception ex)
            {
                ex.Message.ToString();

            }


        }

        private void dataGrid1_Resize(object sender, EventArgs e)
        {
            try
            {
                //cboItemName.Width = DtItemDesc.Width - 20;
                //cboItemCode.Width = DtItemCode.Width - 20;
            }
            catch (Exception ex)
            {
                ex.Message.ToString();
            }
        }

        private void dataGrid1_Leave(object sender, EventArgs e)
        {
            try
            {

            }
            catch (Exception ex)
            {
                ex.Message.ToString();
            }

        }

        private void textNoofRows_Leave(object sender, EventArgs e)
        {
            if (textNoofRows.Text != "")
            {
                if (textStoreInwards.Text.Length != 0)
                    TotalRows = Convert.ToInt32(textNoofRows.Text) - dt.Rows.Count;
                if (TotalRows < 0)
                    TotalRows = dt.Rows.Count;
                if (textStoreInwards.Text.Length == 0)
                {
                    dt.Rows.Clear();
                    TotalRows = Convert.ToInt32(textNoofRows.Text);
                }
                DataRow dr;
                for (int i = 0; i < TotalRows; i++)
                {
                    dr = dt.NewRow();
                    dr[0] = "";
                    dr[1] = "";
                    dr[2] = "";
                    dr[3] = "";
                    dr[4] = "";
                    dr[5] = "";
                    dr[6] = "";
                    dr[7] = "";
                    dr[8] = "";
                    dr[9] = "";
                    dr[10] = "";
                    dr[11] = "";
                    dr[12] = "";
                    dr[13] = "";
                    dr[14] = "";
                    dr[15] = "";
                    dr[16] = "";
                    dr[17] = "";
                    dr[18] = "";
                    dr[19] = "";
                    dt.Rows.Add(dr);
                    DtChallanQty.ReadOnly = false;
                    DtRecdQty.ReadOnly = false;
                    DtAcceptedQty.ReadOnly = false;
                }
                dataGrid1.DataMember = "myDT";
                dataGrid1.DataSource = ds;
            }
        }

        private void button3_Click(object sender, EventArgs e)
        {
            loadJobWorkAnxx();
        }

        private void DeleteMRN()
        {
            bool tran = false;
            try
            {
                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    Database.BeginTransaction();
                    tran = true;
                    string strsql = "Select StoreInwards.srno,StoreInwards.ItemCode,ChallanQty,RecdQty,AcceptedQty,Item.stkInhand from StoreInwards inner join item on item.companyname= StoreInwards.CompanyName and " +
                        " StoreInwards.itemcode=item.itemcode where srno='" + textStoreInwards.Text + "'"; ;
                    DataTable dt = Database.GetDataTable(strsql);
                    for (int i = 0; i <= dt.Rows.Count - 1; i++)
                    {
                        double StockInHand = 0;
                        double DiffrenceChallanQty = 0;
                        double DiffrenceRecdQty = 0;
                        double DiffrenceAcceptedQty = 0;

                        DiffrenceChallanQty = 0 - Convert.ToDouble(dt.Rows[i]["ChallanQty"].ToString());
                        DiffrenceRecdQty = 0 - Convert.ToDouble(dt.Rows[i]["RecdQty"].ToString());
                        DiffrenceAcceptedQty = 0 - Convert.ToDouble(dt.Rows[i]["AcceptedQty"].ToString());
                        string itemcode = dt.Rows[i]["itemcode"].ToString();
                        StockInHand = GetStock_Item(itemcode);
                        StockInHand = StockInHand + DiffrenceAcceptedQty;

                        PostMRNAbsolute(itemcode, StockInHand, DiffrenceAcceptedQty, SavedLineGodown(textStoreInwards.Text, itemcode)); // MRN-GODOWN

                    }
                    Database.myreader.Close();
                    #region Check Jobwork Challan for this invoice
                    int Rec = Convert.ToInt32(Database.GetExecuteNonQueryCommand_retrun("select count(*) from Challan5AInward where companyname='" +
                         comboCompanyName.Text + "' and InwardNo='" + textStoreInwards.Text + "' "));
                    if (Rec > 0)
                    {
                        DialogResult dr = MessageBox.Show("Job Work Challan found with this MRN.\nJob Challan Qty will also be delete.\nStill you wants to Delete? " + Prefix, "Store Inwards",
                                                                            MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                        if (dr.CompareTo(DialogResult.No) == 0)
                        {
                            if (tran)
                                Database.RollBackTransaction();
                            return;
                        }
                        else
                        {
                            double DiffrenceAcceptedQty = 0;
                            Database.myreader = Database.GetExecuteReaderCommand("select StoreInwards.srno,ChallanSubCode,Challan5AInward.Srno as JobInwrdSrno,StoreInwards.AcceptedQty from StoreInwards inner join Challan5AInward on StoreInwards.SrNo=Challan5AInward.InwardNo where Challan5AInward.InwardNo = '"
                                + textStoreInwards.Text + "'");
                            while (Database.myreader.Read())
                            {
                                DiffrenceAcceptedQty = Convert.ToDouble(Database.myreader["AcceptedQty"].ToString());
                                string challansubcode = Database.myreader["ChallanSubCode"].ToString();
                                string JobInwrdSrno = Database.myreader["JobInwrdSrno"].ToString();
                                Database.GetExecuteNonQueryCommand("UPDATE Despatch..ChallanItem SET PendingQty=PendingQty + " + DiffrenceAcceptedQty
                                    + " WHERE (Code+'/'+LTRIM(STR(SubCode))='" + challansubcode + "')");
                                Database.GetExecuteNonQueryCommand("insert into Challan5AInwarddelete(companyname,sysdate,SrNO,yr,BuyerName,BuyerAddress,CombineChallanNo,totalQty,transportername,vehicalno,natureOfProcess,transId,Mrno,DescOfGoods,Unit,OrderQty,AcceptedQty,Remarks,ChallanSubCode,InwardNo) select companyname,sysdate,SrNO,yr,BuyerName,BuyerAddress,CombineChallanNo,totalQty,transportername,vehicalno,natureOfProcess,transId,Mrno,DescOfGoods,Unit,OrderQty,AcceptedQty,Remarks,ChallanSubCode,InwardNo from Challan5AInward WHERE SrNo='"
                                    + JobInwrdSrno + "' and ChallanSubCode='" + challansubcode + "'");
                                string query = "Delete from  Challan5AInward WHERE SrNo='" + JobInwrdSrno + "' and ChallanSubCode='" + challansubcode + "'";
                                Database.GetExecuteNonQueryCommand(query);
                            }
                            Database.myreader.Close();
                        }
                    }
                    #endregion

                    Database.GetExecuteNonQueryCommand("delete from storeinwards where srno = '" + textStoreInwards.Text + "'");
                    Database.GetExecuteNonQueryCommand("delete from storeinwardspayment where srno = '" + textStoreInwards.Text + "'");
                    Database.CommitTransaction();
                    tran = false;
                    Database.Closeconnection();
                    Utility.UserInformation("Delete", "Inwards No " + textStoreInwards.Text + " is deleted while cancelling Challan5A");
                    MessageBox.Show("Inwards No " + textStoreInwards.Text + " is deleted successfully while cancelling Challan5A");
                }

            }
            catch (Exception ex)
            {
                if (tran)
                    Database.RollBackTransaction();
                MessageBox.Show("Problem with deletion of MRN :" + ex.Message);
            }
        }

        private void button1_Click(object sender, EventArgs e)
        {
            if (comboSubCategory.Text.ToUpper() == "SELF")
            {
                string Jobno = checkedListBox1.Items[checkedListBox1.SelectedIndex].ToString();
                TabClass.OpenForm(new frmPrintChallan5A(Jobno));
            }
        }
    }
}
