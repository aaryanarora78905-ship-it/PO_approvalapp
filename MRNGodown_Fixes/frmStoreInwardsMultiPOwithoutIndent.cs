// =============================================================================
// MRN-GODOWN COPY — do not compile next to original.
// Replace frmStoreInwardsMultiPOwithoutIndent.cs after review. Search tag: MRN-GODOWN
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
//   220    EnsureMRNGodownUi(); // MRN-GODOWN
//   655    // MRN-GODOWN helper: one godown for the whole MRN.
//   796    // MRN-GODOWN WHERE: former UpdateStock_Item call. WHY: same qty, book chosen on the MRN.
//   1033   ApplySavedMRNGodown(textStoreInwards.Text); // MRN-GODOWN
//   1057   ResetMRNGodownForNew(); // MRN-GODOWN
//   1142   LoadMRNGodownList(); // MRN-GODOWN
//   1849   MessageBox.Show("Please select godown"); // MRN-GODOWN
//   2041   + dtpEway.Value.ToString("yyyy-MM-dd") + "'," + Utility.SafeConvertToDouble(txtTDS.Text) + ",'" + MRNGodownSql() + "')")
//   3032   ApplySavedMRNGodown(textStoreInwards.Text); // MRN-GODOWN
//   3511   MessageBox.Show("Please select godown"); // MRN-GODOWN
//   4363   LoadMRNGodownList(); // MRN-GODOWN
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
    public partial class frmStoreInwardsMultiPOwithoutIndent : Form
    {
        bool IsDiff = false;
        bool IsAllCkeck = false;
        DateTime dtOld = new DateTime();

        public static bool IsPurchaseRegister = false;
        public static string InwardNo = "";
        private DataSet ds = new DataSet("myDs");
        private DataTable dt = new DataTable("myDT");
        // bool IsUpdate = false;
        DataGridTableStyle dataGridStyle = new DataGridTableStyle();
        ComboBox cboItemCode = new ComboBox();
        ComboBox cboAdvlicense = new ComboBox();

        DataGridBoolColumn DtIsChecked = new DataGridBoolColumn();
        DataGridTextBoxColumn DtItemCode = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtItemDesc = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtUnit = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtOrderQty = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtPendingQty = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtChallanQty = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtRecdQty = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtAccptedQty = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtRemarks = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtPurpose = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtPOUnit = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtRate = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtIndentSubCode = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtPONo = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DttransId = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtAdvlicense = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtQtyPcs = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtCGSTPer = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtCGSTAmount = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtSGSTPer = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtSGSTAmount = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtIGSTPer = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtIGSTAmount = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtNetWt = new DataGridTextBoxColumn();
        DataGridTextBoxColumn DtHSNCode = new DataGridTextBoxColumn();

        DataGridTextBoxColumn DtLineGodown = new LineGodownColumn();
        ComboBox cboLineGodown = new ComboBox();
        bool lineGodownBusy;
        bool rollGridHooked;
        bool lineGodownHooked;

        ArrayList ArrItemCode = new ArrayList();
        ArrayList ArrRate = new ArrayList();
        ArrayList ArrInwardUniqueNo = new ArrayList();

        string Prefix = "";
        int TotalItemCount = 0;
        public frmStoreInwardsMultiPOwithoutIndent()
        {
            InitializeComponent();
            Tools.CallFunction.Form_Load(Form_Load, this.Name);
        }
        private void Form_Load()
        {
            new ComboFilter(comboPartyName, true);
            btnDelete.Enabled = false;
            textExice.Enabled = false;
            //checkedListBox1.Visible = false;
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

            dateBLDate.CustomFormat = Tools.ToolsCommonFunction.ERPDateSettings();
            dateBLDate.Format = DateTimePickerFormat.Custom;

            dtpEway.CustomFormat = Tools.ToolsCommonFunction.ERPDateSettings();
            dtpEway.Format = DateTimePickerFormat.Custom;

            dtp_G_Inw_Date.CustomFormat = Tools.ToolsCommonFunction.ERPDateSettings();
            dtp_G_Inw_Date.Format = DateTimePickerFormat.Custom;

            btnUpdate.Enabled = false;
            if (Database.OpenConnection(Utility.MaterialConnectionString))
            {
                Database.myreader = Database.GetExecuteReaderCommand("select name from factoryinfo");
                while (Database.myreader.Read())
                    comboCompanyName.Items.Add(Database.myreader["name"].ToString());
                Database.myreader.Close();

                Database.myreader = Database.GetExecuteReaderCommand("select * from PurchaseCategory");
                while (Database.myreader.Read())
                    comboReport.Items.Add(Database.myreader[1].ToString());
                Database.myreader.Close();


                Database.myreader = Database.GetExecuteReaderCommand("select PaymentTermname  from paymenttermsmaster " +
             " where Type='Purchase' and isdelflag=0 order by paymenttermname");
                while (Database.myreader.Read())
                    comboPaymentTerms.Items.Add(Database.myreader["PaymentTermname"].ToString());
                Database.myreader.Close();

                Database.myreader = Database.GetExecuteReaderCommand("select distinct(transportname) from storeinwardspayment order by transportname");
                while (Database.myreader.Read())
                    comboTransportName.Items.Add(Database.myreader[0].ToString());
                Database.myreader.Close();

                Database.myreader = Database.GetExecuteReaderCommand("select ItemName from Item where companyname = '"
                            + comboCompanyName.Text + "' order by itemname");
                while (Database.myreader.Read())
                    comboItemName.Items.Add(Database.myreader[0].ToString());
                Database.myreader.Close();



                Database.myreader = Database.GetExecuteReaderCommand("select distinct(category) from categorymaster order by category");
                while (Database.myreader.Read())
                    comboCategory.Items.Add(Database.myreader[0].ToString());
                Database.myreader.Close();

                Database.myreader = Database.GetExecuteReaderCommand("select distinct(depttname) from ItemDeptt order by depttname");
                while (Database.myreader.Read())
                    comboDeptt.Items.Add(Database.myreader[0].ToString());
                Database.myreader.Close();

                Database.Closeconnection();
            }

            if (comboReport.Items.Count > 0)
                comboReport.SelectedIndex = 0;
            if (comboDeptt.Items.Count > 0)
                comboDeptt.SelectedIndex = 0;
            comboTypeOfPO.SelectedIndex = 0;
            comboYear.Text = frmDefaultVale.Year;
            comboCompanyName.Text = frmDefaultVale.CompanyName;
            DesignTableStyle();

            cboAdvlicense.Items.Add("");


            if (Database.OpenConnection(Utility.DespacthConnectionString))
            {
                Database.myreader = Database.GetExecuteReaderCommand("select advlicenseno from advlicense  where companyname = '"
                 + comboCompanyName.Text + "' order by advlicenseno");
                while (Database.myreader.Read())
                {
                    comboAdvanceLicense.Items.Add(Database.myreader[0].ToString());
                    cboAdvlicense.Items.Add(Database.myreader[0].ToString());
                }
                Database.myreader.Close();
            }
            if (Database.OpenConnection(Utility.MaterialConnectionString))
            {
                Database.myreader = Database.GetExecuteReaderCommand("select Ledgername from ledgermaster where category = 'Expense' and companyname = '"
                 + comboCompanyName.Text + "' order by Ledgername");
                while (Database.myreader.Read())
                    comboExpenseHead.Items.Add(Database.myreader[0].ToString());
                Database.myreader.Close();
            }
            if (comboExpenseHead.Items.Count > 0)
                comboExpenseHead.SelectedIndex = 0;

            if (IsPurchaseRegister)
            {
                textStoreInwards.Text = InwardNo;
                ReadData(true);
            }

            groupFormtoissue.Visible = false;
            DateTime dt = dateTimePicker1.Value;
            //comboYear.Text = Utility.YRfromDate(dt);
            if (frmDefaultVale.Year != Utility.YRfromDate(dt))
            {
                dateTimePicker1.Value = AccountCommonFunction.EndYearStart();
                comboYear.Text = frmDefaultVale.Year;
            }
            else
                comboYear.Text = frmDefaultVale.Year;

            dtOld = dateTimePicker1.Value;
            EnsureMRNGodownUi(); // MRN-GODOWN
            Cursor = Cursors.Arrow;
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

            dataGridStyle.GridColumnStyles.Add(DtIsChecked);
            dataGridStyle.GridColumnStyles.Add(DtItemDesc);
            dataGridStyle.GridColumnStyles.Add(DtItemCode);
            dataGridStyle.GridColumnStyles.Add(DtLineGodown);
            dataGridStyle.GridColumnStyles.Add(DtUnit);
            dataGridStyle.GridColumnStyles.Add(DtOrderQty);
            dataGridStyle.GridColumnStyles.Add(DtPendingQty);
            dataGridStyle.GridColumnStyles.Add(DtChallanQty);
            dataGridStyle.GridColumnStyles.Add(DtRecdQty);
            dataGridStyle.GridColumnStyles.Add(DtAccptedQty);
            dataGridStyle.GridColumnStyles.Add(DtPurpose);
            dataGridStyle.GridColumnStyles.Add(DtRemarks);
            dataGridStyle.GridColumnStyles.Add(DtPOUnit);
            dataGridStyle.GridColumnStyles.Add(DtRate);
            dataGridStyle.GridColumnStyles.Add(DtIndentSubCode);
            dataGridStyle.GridColumnStyles.Add(DtPONo);
            dataGridStyle.GridColumnStyles.Add(DttransId);
            dataGridStyle.GridColumnStyles.Add(DtAdvlicense);
            dataGridStyle.GridColumnStyles.Add(DtQtyPcs);


            dataGridStyle.GridColumnStyles.Add(DtCGSTPer);
            dataGridStyle.GridColumnStyles.Add(DtCGSTAmount);
            dataGridStyle.GridColumnStyles.Add(DtSGSTPer);
            dataGridStyle.GridColumnStyles.Add(DtSGSTAmount);
            dataGridStyle.GridColumnStyles.Add(DtIGSTPer);
            dataGridStyle.GridColumnStyles.Add(DtIGSTAmount);
            dataGridStyle.GridColumnStyles.Add(DtNetWt);
            dataGridStyle.GridColumnStyles.Add(DtHSNCode);

            DtIsChecked.HeaderText = "Check";
            DtIsChecked.MappingName = "Check";
            DtIsChecked.AllowNull = false;
            DtIsChecked.Width = 50;


            DtItemCode.HeaderText = "ItemCode";
            DtItemCode.MappingName = "ItemCode";
            DtItemCode.Width = 90;
            DtItemCode.ReadOnly = true;

            DtItemDesc.HeaderText = "ItemDesc";
            DtItemDesc.MappingName = "ItemDesc";
            DtItemDesc.Width = 480;
            DtItemDesc.ReadOnly = true;

            DtUnit.HeaderText = "IndentUnit";
            DtUnit.MappingName = "IndentUnit";
            DtUnit.Width = 100;
            DtUnit.ReadOnly = true;

            DtOrderQty.HeaderText = "OrderQty";
            DtOrderQty.MappingName = "OrderQty";
            DtOrderQty.Width = 80;
            DtOrderQty.ReadOnly = true;

            DtPendingQty.HeaderText = "PendingQty";
            DtPendingQty.MappingName = "PendingQty";
            DtPendingQty.Width = 140;
            DtPendingQty.ReadOnly = true;

            DtChallanQty.HeaderText = "ChallanQty";
            DtChallanQty.MappingName = "ChallanQty";
            DtChallanQty.Width = 100;

            DtRecdQty.HeaderText = "RecdQty";
            DtRecdQty.MappingName = "RecdQty";
            DtRecdQty.Width = 100;

            DtAccptedQty.HeaderText = "AcceptedQty";
            DtAccptedQty.MappingName = "AcceptedQty";
            DtAccptedQty.Width = 100;

            DtPurpose.HeaderText = "Purpose";
            DtPurpose.MappingName = "Purpose";
            DtPurpose.Width = 100;

            DtRemarks.HeaderText = "Remarks";
            DtRemarks.MappingName = "Remarks";
            DtRemarks.Width = 100;

            DtPOUnit.HeaderText = "POUnit";
            DtPOUnit.MappingName = "POunit";
            DtPOUnit.Width = 100;
            DtPOUnit.ReadOnly = true;

            DtRate.HeaderText = "Rate";
            DtRate.MappingName = "Rate";
            DtRate.Width = 100;
            DtRate.ReadOnly = true;


            DtIndentSubCode.HeaderText = "IndentSubCode";
            DtIndentSubCode.MappingName = "IndentSubCode";
            DtIndentSubCode.Width = 140;
            DtIndentSubCode.ReadOnly = true;

            DtPONo.HeaderText = "PONo";
            DtPONo.MappingName = "PONo";
            DtPONo.Width = 140;
            DtPONo.ReadOnly = true;

            DttransId.HeaderText = "PurchaseTransId";
            DttransId.MappingName = "PurchaseTransId";
            DttransId.Width = 130;
            DttransId.ReadOnly = true;

            DtAdvlicense.HeaderText = "Advancelicense";
            DtAdvlicense.MappingName = "Advancelicense";
            DtAdvlicense.Width = 140;
            DtAdvlicense.ReadOnly = false;

            DtQtyPcs.HeaderText = "Qtypcs";
            DtQtyPcs.MappingName = "Qtypcs";
            DtQtyPcs.Width = 120;
            DtQtyPcs.ReadOnly = false;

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


            DtNetWt.HeaderText = "NetWt";
            DtNetWt.MappingName = "NetWt";
            DtNetWt.Width = 50;

            DtHSNCode.HeaderText = "HSNCode";
            DtHSNCode.MappingName = "HSNCode";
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
            DataColumn dc = new DataColumn("Check", System.Type.GetType("System.Boolean"));
            dt.Columns.Add(dc);
            dc = new DataColumn("Itemcode", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("ItemDesc", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("OrderQty", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("IndentUnit", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("PendingQty", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("ChallanQty", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("RecdQty", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("AcceptedQty", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("Purpose", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("Remarks", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("POUnit", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("Rate", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("IndentSubCode", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("PONo", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("PurchaseTransId", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);

            dc = new DataColumn("Advancelicense", System.Type.GetType("System.String"));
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
            dc = new DataColumn("NetWt", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);
            dc = new DataColumn("HSNCODE", System.Type.GetType("System.String"));
            dt.Columns.Add(dc);

            dc = new DataColumn("LineGodown", System.Type.GetType("System.String"));
            dc.DefaultValue = MRNStoreBook;
            dt.Columns.Add(dc);


            cboAdvlicense.Width = 120;
            DtAdvlicense.TextBox.Controls.Add(cboAdvlicense);

            cboAdvlicense.SelectedIndexChanged += new EventHandler(cboSelectedIndexChanged);
            cboAdvlicense.Leave += new EventHandler(cboSelectedIndexChanged);

            DtChallanQty.TextBox.KeyPress += (Keypress);
            DtRate.TextBox.KeyPress += (Keypress);
            DtAccptedQty.TextBox.KeyPress += (Keypress);
            DtRecdQty.TextBox.KeyPress += (Keypress);
            DtRecdQty.TextBox.Leave += (LeaveAcceted);

            DtChallanQty.TextBox.LostFocus += LeaveChalln;
            DtChallanQty.TextBox.Leave += LeaveChalln;


            DtAccptedQty.TextBox.Leave += (LeaveAcceted);

            DtRate.TextBox.Leave += (LeaveAcceted);

            DtAccptedQty.TextBox.LostFocus += (LeaveAcceted);
            DtRate.TextBox.LostFocus += (LeaveAcceted);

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
                if (dataGrid1[dataGrid1.CurrentRowIndex, 0].ToString() != "True") return;

                double dblcgstper = 0;
                double dblsgstper = 0;
                double dbligstper = 0;
                double dblcgstAmt = 0;
                double dblsgstAmt = 0;
                double dbligstAmt = 0;


                double rate = 0;
                double qty = 0;
                // qty = Math.Round(Utility.SafeConvertToDouble(ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["AcceptedQty"].ToString()), 3);

                ///
                /// ADD ERPQtyDigit 
                /// 16-06-2020
                /// Change by nikhil
                ///
                qty = Math.Round(Utility.SafeConvertToDouble(ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["AcceptedQty"].ToString()), FrmMain.ERPQtyDigit);
                ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["AcceptedQty"] = qty;
                double DiscAmt = 0;
                double DiscPer = 0;

                double currrate = Utility.SafeConvertToDouble(ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["Rate"].ToString());
                // ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["Rate"] = Math.Round(currrate, 3);

                ///
                /// ADD ERPRateDigit 
                /// 16-06-2020
                /// Change by nikhil
                ///
                ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["Rate"] = Math.Round(currrate, FrmMain.ERPRateDigit);
                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    Database.myreader = Database.GetExecuteReaderCommand("select Discount from Vw_PurchaseOrder where Purchasecode = '"
                            + dataGrid1[dataGrid1.CurrentRowIndex, 15].ToString() + "' and Itemcode = '" + dataGrid1[dataGrid1.CurrentRowIndex, 2].ToString()
                            + "' and transid=" + Utility.SafeConvertToDouble(dataGrid1[dataGrid1.CurrentRowIndex, 16].ToString()) + "");
                    if (Database.myreader.Read())
                        DiscPer = Math.Round(Convert.ToDouble(Database.myreader[0].ToString()), 6);
                    Database.myreader.Close();
                }
                if (DiscPer > 0)
                    //DiscAmt = Math.Round(((currrate * DiscPer) / 100), 2);
                    ///
                    /// ADD ERPAmoutnDigit 
                    /// 16-06-2020
                    /// Change by nikhil
                    ///

                    DiscAmt = Math.Round(((currrate * DiscPer) / 100), FrmMain.ERPAmoutnDigit);
                rate = (currrate - DiscAmt);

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
                if (btnSave.Enabled)
                {
                    //double challanqty = Math.Round(Utility.SafeConvertToDouble(ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["ChallanQty"]), 3);
                    ///
                    /// ADD ERPQtyDigit 
                    /// 16-06-2020
                    /// Change by nikhil
                    ///
                    double CHALLNQTY = Math.Round(Utility.SafeConvertToDouble(ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["ChallanQty"].ToString()), FrmMain.ERPQtyDigit);

                    ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["RecdQty"] = CHALLNQTY;
                    ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["AcceptedQty"] = CHALLNQTY;

                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("LeaveChallan:" + ex.Message);
            }
        }

        private void cboSelectedIndexChanged(object sender, System.EventArgs e)
        {
            ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["Advancelicense"] = cboAdvlicense.Text;
        }

        //private void cboadvlicense_leave(object sender, EventArgs e)
        //{
        //    if (cboAdvlicense.Text == "")
        //        ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["Advancelicense"] = "";
        //}

        private double GetStock_Item(string Itemcode)
        {
            double StockInHand = 0;
            Database.myreader = Database.GetExecuteReaderCommand("select * from item where itemcode ='" + Itemcode + "' and CompanyName ='"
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

        private void CommitGridEdit()
        {
            try
            {
                if (dataGrid1.DataSource != null)
                {
                    CurrencyManager cm = (CurrencyManager)BindingContext[dataGrid1.DataSource, dataGrid1.DataMember];
                    if (cm != null)
                        cm.EndCurrentEdit();
                }
            }
            catch (Exception)
            {
            }
            try
            {
                if (dataGrid1.CurrentCell.RowNumber < 0 || dataGrid1.TableStyles.Count == 0)
                    return;
                DataGridColumnStyle col = dataGrid1.TableStyles[0].GridColumnStyles[dataGrid1.CurrentCell.ColumnNumber];
                dataGrid1.EndEdit(col, dataGrid1.CurrentCell.RowNumber, false);
                if (dataGrid1.CurrentRowIndex >= 0 && cboLineGodown.Text.Length > 0 && col.MappingName == "LineGodown")
                    ds.Tables["myDT"].Rows[dataGrid1.CurrentRowIndex]["LineGodown"] = cboLineGodown.Text;
            }
            catch (Exception)
            {
            }
        }

        private bool RowTicked(int row)
        {
            object cell = null;
            try
            {
                cell = dataGrid1[row, 0];
            }
            catch (Exception)
            {
                cell = ds.Tables["myDT"].Rows[row]["Check"];
            }
            if (cell is bool)
                return (bool)cell;
            string mark = Convert.ToString(cell);
            return string.Equals(mark, "True", StringComparison.OrdinalIgnoreCase) || mark == "1";
        }

        private List<MrnRollMaterial.Line> ReadRollLines()
        {
            CommitGridEdit();
            List<MrnRollMaterial.Line> list = new List<MrnRollMaterial.Line>();
            DataTable table = ds.Tables["myDT"];
            if (table == null)
                return list;
            for (int i = 0; i < table.Rows.Count; i++)
            {
                DataRow row = table.Rows[i];
                if (row.RowState == DataRowState.Deleted)
                    continue;
                bool ticked = RowTicked(i);
                if (ticked)
                    row["Check"] = true;
                string code = Convert.ToString(row["ItemCode"]).Trim();
                string godown = Convert.ToString(row["LineGodown"]).Trim();
                if (!ticked || code.Length == 0)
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

        private void RollCheckMouseUp(object sender, MouseEventArgs e)
        {
            DataGrid.HitTestInfo hit = dataGrid1.HitTest(e.X, e.Y);
            if (hit.Type == DataGrid.HitTestType.Cell && hit.Column == 0 && hit.Row >= 0 && ds.Tables.Contains("myDT") && hit.Row < ds.Tables["myDT"].Rows.Count)
            {
                try
                {
                    ds.Tables["myDT"].Rows[hit.Row]["Check"] = RowTicked(hit.Row);
                }
                catch (Exception)
                {
                }
            }
            if (mrnRolls != null && !lineGodownBusy)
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
                dataGrid1.MouseUp += new MouseEventHandler(RollCheckMouseUp);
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

        private void PostMRNQty(string itemCode, double stock, string poUnit)
        {
            PostMRNQty(itemCode, stock, poUnit, MRNGodownName());
        }

        private void PostMRNQty(string itemCode, double stock, string poUnit, string godownName)
        {
            string godown = godownName == null || godownName.Trim().Length == 0 ? MRNGodownName() : godownName.Trim();
            if (IsStoreBook(godown))
                UpdateStock_Item(itemCode, stock, poUnit);
            else
                UpdateWarehouseStock(itemCode, ConvertMRNStockQty(itemCode, stock, poUnit), godown);
            ConsumeRollPass();
        }

        private void UpdateStock_Item(string ItemCode, double Stock, string POUnit)
        {
            string itemunit = "";
            Database.myreader = Database.GetExecuteReaderCommand("select unit from item where itemcode ='"
                + ItemCode + "' and CompanyName ='" + comboCompanyName.Text + "'");
            if (Database.myreader.Read())
                itemunit = Database.myreader["unit"].ToString();
            Database.myreader.Close();


            if (POUnit == "MT" && (itemunit == "KG" || itemunit == "KGS"))
                Stock = Stock * 1000;

            Database.GetExecuteNonQueryCommand("update item set stkInhand = stkInhand +  " + Stock
                                 + " where itemcode = '" + ItemCode + "' and Companyname = '"
                                 + comboCompanyName.Text + "'");
        }

        private void UpdatePendingQty_FinalQuotation(string purchasecode, double Qty, string SubCode)
        {
            Database.GetExecuteNonQueryCommand("update finalQuotation set pendingQty = " + Qty
                      + "where ` = '" + purchasecode + "' and Subcode  = '" + SubCode + "'");
        }
        private void UpdatePendingQty_FinalQuotation_Itemcode(string purchasecode, double Qty, string Itemcode, int transid)
        {
            Database.GetExecuteNonQueryCommand("update finalQuotation set pendingQty = " + Qty
                      + "where purchasecode = '" + purchasecode + "' and itemcode  = '" + Itemcode + "' and transid=" + transid + " ");
        }

        private double GetUnitConversion(string ItemCode, string unit, string POUnit, double POQty)
        {
            double qty = 0;
            bool IsAvail = false;
            if (unit != POUnit)
            {
                Database.myreader = Database.GetExecuteReaderCommand("select unitconv from unitconversion where itemcode = '"
                  + ItemCode + "' and fromunit = '" + unit + "' and tounit = '" + POUnit + "'");
                if (Database.myreader.Read())
                {
                    qty = POQty / Convert.ToDouble(Database.myreader[0].ToString());
                    IsAvail = true;
                }
                Database.myreader.Close();
                if (!IsAvail)
                    qty = POQty;
            }
            else
                qty = POQty;
            return qty;
        }

        private bool CheckUnitConversion_IndentNo(string ItemCode, string unit, string POUnit, string IndentNo)
        {
            bool IsAvail = false;
            if (unit.ToUpper() != POUnit.ToUpper())
            {
                Database.OpenConnection(Utility.MaterialConnectionString);
                Database.myreader = Database.GetExecuteReaderCommand("select unitconv from unitconversion where itemcode = '"
                  + ItemCode + "' and fromunit = '" + unit + "' and tounit = '" + POUnit + "' and IndentNo = '"
                  + IndentNo + "'");
                if (Database.myreader.Read())
                    IsAvail = true;
                Database.myreader.Close();
                Database.Closeconnection();
            }
            else
                IsAvail = true;

            return IsAvail;
        }

        private void comboTypeOfPO_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (Database.OpenConnection(Utility.MaterialConnectionString))
            {
                Database.myreader = Database.GetExecuteReaderCommand("select * from PurchaseCategory where Category = '" + comboReport.Text + "'");
                if (Database.myreader.Read())
                    Prefix = Database.myreader[2].ToString();
                Database.myreader.Close();
                Database.Closeconnection();
            }

            dt.Rows.Clear();
            checkedListBox1.Items.Clear();
            if (comboTypeOfPO.SelectedIndex == 0)
            {
                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    Database.myreader = Database.GetExecuteReaderCommand("select * from  PurchasePayment where TypeOfPO = '" + comboTypeOfPO.Text
                                     + "' and Companyname = '" + comboCompanyName.Text + "'");
                    while (Database.myreader.Read())
                        checkedListBox1.Items.Add(Database.myreader["PurchaseCode"].ToString());
                    Database.myreader.Close();
                    Database.Closeconnection();
                }
            }
            else
            {
                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    Database.myreader = Database.GetExecuteReaderCommand("select * from  PurchasePayment where TypeOfPO = '" + comboTypeOfPO.Text
                                    + "' and Companyname = '" + comboCompanyName.Text
                                    + "' and PurchaseCode like '%" + Prefix + "/%'");
                    while (Database.myreader.Read())
                        checkedListBox1.Items.Add(Database.myreader["PurchaseCode"].ToString());
                    Database.myreader.Close();
                    Database.Closeconnection();
                }
            }
        }

        private void textStoreInwards_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            try
            {
                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    string Compname = "";
                    string PartyName = "";
                    string PONo = "";
                    string Reportname = "";
                    //IsUpdate = false;
                    ArrItemCode.Clear();
                    dt.Rows.Clear();
                    DataRow dr;

                    Database.myreader = Database.GetExecuteReaderCommand("select * from Vw_StoreInwards where SrNo = '"
                                  + textStoreInwards.Text + "' and PONo != 'No PO'");
                    while (Database.myreader.Read())
                    {
                        //  IsUpdate = true;
                        btnUpdate.Enabled = true;
                        btnSave.Enabled = false;
                        ArrItemCode.Add(Database.myreader["IndentSubCode"].ToString());
                        dr = dt.NewRow();
                        dr[0] = "True";
                        dr[2] = Database.myreader["ItemName"].ToString();
                        dr[1] = Database.myreader["ItemCode"].ToString();
                        dr[4] = Database.myreader["Unit"].ToString();
                        dr[3] = Database.myreader["OrderQty"].ToString();
                        dr[5] = Database.myreader["PendingQty"].ToString();
                        dr[6] = Database.myreader["ChallanQty"].ToString();
                        dr[7] = Database.myreader["RecdQty"].ToString();
                        dr[8] = Database.myreader["AcceptedQty"].ToString();
                        dr[9] = Database.myreader["Purpose"].ToString();
                        dr[10] = Database.myreader["Expr1"].ToString();
                        dr[12] = Database.myreader["Rate"].ToString();
                        dr[13] = Database.myreader["IndentSubCode"].ToString();
                        dr[14] = Database.myreader["transid"].ToString();
                        dr[15] = Database.myreader["Advlicenseno"].ToString();
                        dr[16] = Database.myreader["Qtypcs"].ToString();


                        dr[18] = Database.myreader["CGSTPer"].ToString();
                        dr[19] = Database.myreader["CGSTAmount"].ToString();
                        dr[20] = Database.myreader["SGSTPer"].ToString();
                        dr[21] = Database.myreader["SGSTAmount"].ToString();
                        dr[22] = Database.myreader["IGSTPer"].ToString();
                        dr[23] = Database.myreader["IGSTAmount"].ToString();

                        dr[24] = Database.myreader["netwt"].ToString();
                        dr[25] = Database.myreader["hsncode"].ToString();

                        dateTimePicker1.Value = (DateTime)Database.myreader["sysDate"];
                        PartyName = Database.myreader["PartyName"].ToString();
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
                        Compname = Database.myreader["CompanyName"].ToString();
                        dateTimeChallan.Text = Database.myreader["ChallanDate"].ToString();

                        Reportname = Database.myreader["ReportType"].ToString();

                        textFrieght.Text = Database.myreader["Frieght"].ToString();
                        textPkg.Text = Database.myreader["PkgFwd"].ToString();
                        textOtherCharge.Text = Database.myreader["OtherChg"].ToString();
                        textBillAmount.Text = Database.myreader["BillAmount"].ToString();

                        comboCompanyName.Enabled = false;
                        //comboTypeOfPO.Enabled = false;
                        PONo = Database.myreader["PONo"].ToString();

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

                        comboReportType.Text = Database.myreader["Expr2"].ToString();

                        textDiscAmt.Text = Database.myreader["InwardDiscAmt"].ToString();
                        textDisc1Amt.Text = Database.myreader["DiscAmt1"].ToString();

                        //textDiscAmt.Text = Database.myreader["DiscAmt"].ToString();
                        //textDisc1Amt.Text = Database.myreader["DiscAmt1"].ToString();
                        textInsuranceAmount.Text = Database.myreader["InsuranceAmt"].ToString();
                        textSpDutyName.Text = Database.myreader["SpDutyName"].ToString();
                        textSpDutyAmount.Text = Database.myreader["SpDutyAmt"].ToString();

                        textBatchNo.Text = Database.myreader["BatchNo"].ToString();
                        textNote.Text = Database.myreader["Note"].ToString();




                        dt.Rows.Add(dr);
                    }
                    Database.myreader.Close();
                    dataGrid1.DataMember = "myDT";
                    dataGrid1.DataSource = ds;
                    Database.Closeconnection();
                    comboCompanyName.Text = Compname;
                    ApplySavedMRNGodown(textStoreInwards.Text); // MRN-GODOWN
                    comboPartyName.Text = PartyName;
                    comboReport.Text = Reportname;

                    //  comboPONo.Text = PONo;
                }
            }
            catch (Exception ex)
            {
                btnSave.Enabled = true;
                btnUpdate.Enabled = false;
                //IsUpdate = false;
                ErrorMessageBox.Show(ex);
            }
        }

        private void btnInit_Click(object sender, EventArgs e)
        {
            btnSave.Enabled = true;
            //IsUpdate = false;
            btnUpdate.Enabled = false;
            comboCompanyName.Enabled = true;
            comboTypeOfPO.Enabled = true;
            textStoreInwards.Text = "";
            ResetMRNGodownForNew(); // MRN-GODOWN
            dt.Rows.Clear();

            textExDuty.Text = "0";
            textEduCess.Text = "0";
            textHiEduCess.Text = "0";
            textInsuranceAmount.Text = "0";
            textNote.Text = "";
            textInwardHiEduAmt.Text = "0";
            textInwardHiEduPer.Text = "0";
            textInwardEduCessPer.Text = "0";
            textInwardEduCessAmt.Text = "0";
            textInwardExciseAmt.Text = "0";
            textInwardExcisePer.Text = "0";
            textVat.Text = "0";
            textAddVat.Text = "0";
            textInwardVatAmt.Text = "0";
            textInwardVatPer.Text = "0";

            textInwardAddVatAmt.Text = "0";
            textInwardAddVatPer.Text = "0";
            textDiscAmt.Text = "0";
            textDisc1Amt.Text = "0";
            textBillAmount.Text = "0";
            textFrieght.Text = "0";
            textPkg.Text = "0";
        }

        private void btnCancel_Click(object sender, EventArgs e)
        {
            this.Close();
        }



        private void button2_Click(object sender, EventArgs e)
        {
            TabClass.OpenForm(new frmPrintStoreInwards(textStoreInwards.Text));
        }

        private void toolStripButton1_Click(object sender, EventArgs e)
        {
            TabClass.OpenForm(new frmPrintStoreInwards(textStoreInwards.Text));
        }

        private void toolStripButton2_Click(object sender, EventArgs e)
        {
            TabClass.OpenForm(new frmPrintMRN(textMRNo.Text));
        }

        private void button2_Click_1(object sender, EventArgs e)
        {
            try
            {
                Cursor = Cursors.WaitCursor;
                comboPartyName.Items.Clear();
                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {

                    Database.myreader = Database.GetExecuteReaderCommand("select firmname from Vendor where isnull(IsClosed,0)=0 order by firmname");
                    while (Database.myreader.Read())
                        comboPartyName.Items.Add(Database.myreader[0].ToString());
                    Database.myreader.Close();

                    Database.Closeconnection();
                }
                DesignTableStyle();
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

        private void button3_Click(object sender, EventArgs e)
        {
            TabClass.OpenForm(new frmPrintPurchaseOrder());
        }

        private void comboCompanyName_SelectedIndexChanged(object sender, EventArgs e)
        {
            LoadMRNGodownList(); // MRN-GODOWN
            if (Database.OpenConnection(Utility.MaterialConnectionString))
            {
                Database.myreader = Database.GetExecuteReaderCommand("select * from PurchaseCategory where Category = '" + comboReport.Text + "'");
                if (Database.myreader.Read())
                    Prefix = Database.myreader[2].ToString();
                Database.myreader.Close();
                Database.Closeconnection();
            }

            dt.Rows.Clear();
            if (comboTypeOfPO.SelectedIndex == 0)
            {
                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    Database.myreader = Database.GetExecuteReaderCommand("select * from  PurchasePayment where TypeOfPO = '" + comboTypeOfPO.Text
                                     + "' and Companyname = '" + comboCompanyName.Text + "'");
                    while (Database.myreader.Read())
                        checkedListBox1.Items.Add(Database.myreader["PurchaseCode"].ToString());
                    Database.myreader.Close();
                    Database.Closeconnection();
                }
            }
            else
            {
                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    Database.myreader = Database.GetExecuteReaderCommand("select * from  PurchasePayment where TypeOfPO = '" + comboTypeOfPO.Text
                                    + "' and Companyname = '" + comboCompanyName.Text
                                    + "' and PurchaseCode like '%" + Prefix + "/%'");
                    while (Database.myreader.Read())
                        checkedListBox1.Items.Add(Database.myreader["PurchaseCode"].ToString());
                    Database.myreader.Close();
                    Database.Closeconnection();
                }
            }
        }

        private bool SetupListView(DataSet dataToShow)
        {
            try
            {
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

        private void comboItemName_KeyUp(object sender, KeyEventArgs e)
        {
            try
            {
                lvTextFile.Clear();
                string ItemName = comboItemName.Text;
                if (ItemName.Contains("'"))
                    ItemName = ItemName.Replace("'", "''");
                if (Database.OpenConnection_Adapter(Utility.MaterialConnectionString))
                {
                    Database.myadapter = Database.GetAdapterCommand("select itemname from itemcodes where itemname like '%"
                         + ItemName + "%' order by itemname");
                    DataSet dataset1 = new DataSet();
                    Database.myadapter.Fill(dataset1, "itemcodes");
                    SetupListView(dataset1);

                    for (int i = 0; i < lvTextFile.Columns.Count; i++)
                        lvTextFile.Columns[i].Width = 250;

                    string errorInfo = String.Empty;
                    //show data in list view:
                    if (!ShowDataInListView(dataset1, out errorInfo))
                    {
                        MessageBox.Show("Failed to display text file (listview) :\n" + errorInfo,
                            "Load Text File");
                        return;
                    }
                }
                lvTextFile.Visible = true;
            }
            catch (Exception ex)
            {
                ErrorMessageBox.Show(ex);
            }

        }

        private void comboItemName_Leave(object sender, EventArgs e)
        {
            lvTextFile.Visible = false;
        }

        private void lvTextFile_SelectedIndexChanged(object sender, EventArgs e)
        {
            comboItemName.Text = lvTextFile.FocusedItem.SubItems[0].Text;
        }

        private void comboInwardTypeAmt_SelectedIndexChanged(object sender, EventArgs e)
        {
            comboInwardType.SelectedIndex = comboInwardTypeAmt.SelectedIndex;
        }

        private void comboInwardType_SelectedIndexChanged(object sender, EventArgs e)
        {
            comboInwardTypeAmt.SelectedIndex = comboInwardType.SelectedIndex;
        }

        private void checkedListBox1_SelectedIndexChanged(object sender, EventArgs e)
        {
            try
            {
                int count = 0;
                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    string firmname = "";

                    if (btnUpdate.Enabled == true)
                    {
                        dt.Rows.Clear();
                        ArrItemCode.Clear();
                        ArrRate.Clear();

                        Database.myreader = Database.GetExecuteReaderCommand("select * from Vw_StoreInwards where SrNo = '"
                                  + textStoreInwards.Text + "'");
                        while (Database.myreader.Read())
                        {

                            DataRow dr;
                            dr = dt.NewRow();
                            dr[0] = "True";
                            dr[2] = Database.myreader["ItemName"].ToString();
                            dr[1] = Database.myreader["ItemCode"].ToString();
                            dr[4] = Database.myreader["Unit"].ToString();
                            dr[3] = Database.myreader["OrderQty"].ToString();
                            dr[5] = Database.myreader["PendingQty"].ToString();
                            dr[6] = Database.myreader["ChallanQty"].ToString();
                            dr[7] = Database.myreader["RecdQty"].ToString();
                            dr[8] = Database.myreader["AcceptedQty"].ToString();
                            dr[9] = Database.myreader["Purpose"].ToString();
                            dr[10] = Database.myreader["Expr1"].ToString();
                            dr[12] = Database.myreader["Rate"].ToString();
                            dr[13] = Database.myreader["IndentSubcode"].ToString();
                            dr[15] = Database.myreader["transid"].ToString();
                            dr[17] = "0";


                            dr[18] = Database.myreader["CGSTPer"].ToString();
                            dr[19] = Database.myreader["CGSTAmount"].ToString();
                            dr[20] = Database.myreader["SGSTPer"].ToString();
                            dr[21] = Database.myreader["SGSTAmount"].ToString();
                            dr[22] = Database.myreader["IGSTPer"].ToString();
                            dr[23] = Database.myreader["IGSTAmount"].ToString();
                            dr[24] = Database.myreader["Netwt"].ToString();
                            dr[25] = Database.myreader["hsncode"].ToString();
                            ArrRate.Add(Database.myreader["Rate"].ToString());
                            dt.Rows.Add(dr);
                            count = count + 1;
                            ArrItemCode.Add(Database.myreader["IndentSubcode"].ToString());
                            //  textIndentNo.Text = Database.myreader["Expr1"].ToString();
                        }
                        dataGrid1.DataMember = "myDT";
                        dataGrid1.DataSource = ds;
                        Database.myreader.Close();
                        TotalItemCount = count;
                        Database.Closeconnection();

                    }
                    else
                    {
                        ArrayList ArrPurchasecode = new ArrayList();
                        for (int i = 0; i < checkedListBox1.CheckedItems.Count; i++)
                            ArrPurchasecode.Add(checkedListBox1.Items[i].ToString());

                        dt.Rows.Clear();
                        ArrItemCode.Clear();
                        ArrRate.Clear();


                        for (int i = 0; i < ArrPurchasecode.Count; i++)
                        {
                            Database.myreader = Database.GetExecuteReaderCommand("select *,Rate,Firmname,finalquotation.unit as POUnit from Vw_store inner join finalquotation on vw_store.code = finalquotation.subcode and " +
                                                           "finalquotation.purchasecode ='" + ArrPurchasecode[i].ToString()
                                                           + "' and vw_store.companyName ='" + comboCompanyName.Text + "'");

                            while (Database.myreader.Read())
                            {

                                DataRow dr;
                                dr = dt.NewRow();
                                dr[0] = 0;
                                dr[1] = Database.myreader["ItemCode"].ToString();
                                dr[2] = Database.myreader["ItemDesc"].ToString();
                                dr[4] = Database.myreader["Unit"].ToString();
                                dr[3] = Database.myreader["Qty"].ToString();
                                dr[5] = Database.myreader["PendingQty"].ToString();
                                dr[6] = "";
                                dr[7] = "";
                                dr[8] = "";
                                dr[9] = "";
                                dr[10] = "";
                                dr[11] = Database.myreader["POunit"].ToString();
                                ArrRate.Add(Database.myreader["Rate"].ToString());
                                dr[12] = Database.myreader["Rate"].ToString();
                                dr[13] = Database.myreader["code"].ToString();
                                dr[15] = Database.myreader["transid"].ToString();


                                dr[18] = Database.myreader["CGSTPer"].ToString();
                                dr[19] = Database.myreader["CGSTAmount"].ToString();
                                dr[20] = Database.myreader["SGSTPer"].ToString();
                                dr[21] = Database.myreader["SGSTAmount"].ToString();
                                dr[22] = Database.myreader["IGSTPer"].ToString();
                                dr[23] = Database.myreader["IGSTAmount"].ToString();
                                dr[24] = Database.myreader["Netwt"].ToString();
                                dr[25] = Database.myreader["hsncode"].ToString();
                                dt.Rows.Add(dr);
                                count = count + 1;
                                ArrItemCode.Add(Database.myreader["code"].ToString());
                                firmname = Database.myreader["FirmName"].ToString();
                            }

                            dataGrid1.DataMember = "myDT";
                            dataGrid1.DataSource = ds;
                            Database.myreader.Close();
                            Database.myreader = Database.GetExecuteReaderCommand("select * from purchasepayment where purchasecode = '"
                                + ArrPurchasecode[i].ToString() + "'");
                            if (Database.myreader.Read())
                            {
                                textExDuty.Text = Database.myreader["exciseper"].ToString();
                                textVat.Text = Database.myreader["VatPer"].ToString();
                                textEduCess.Text = Database.myreader["EduCessPer"].ToString();
                                textHiEduCess.Text = Database.myreader["HiEduCessPer"].ToString();
                                textAddVat.Text = Database.myreader["AddVatPer"].ToString();
                                comboTaxType.Text = Database.myreader["VatType"].ToString();

                            }
                            Database.myreader.Close();
                            TotalItemCount = count;
                        }
                        Database.Closeconnection();
                        comboPartyName.Text = firmname;

                    }
                }
            }
            catch (Exception ex)
            {
                ErrorMessageBox.Show(ex);
            }

        }

        private string GenerateMRNNo(string category, string subcategory, string companyname, ref int categoryseriesno, ref string series)
        {
            string MRNo = "";

            Database.myreader = Database.GetExecuteReaderCommand("Select series from categorymaster with(nolock) where category = '"
             + comboCategory.Text + "' and subcategory = '" + comboSubCategory.Text + "'");
            if (Database.myreader.Read())
                series = Database.myreader[0].ToString();
            Database.myreader.Close();
            if (series.Length == 0)
            {
                series = "";
                return MRNo;
            }
            Database.myreader = Database.GetExecuteReaderCommand("Select top 1 categoryseriesno from storeinwardspayment where category = '"
             + comboCategory.Text + "' and subcategory = '" + comboSubCategory.Text + "' and companyname = '"
             + comboCompanyName.Text + "' and yr = '" + comboYear.Text + "' order by categoryseriesno desc");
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
            for (int j = 0; j < TotalItemCount; j++)
            {
                double DiscAmt = 0;
                string PurchaseCodeNo = "";
                double DiscPer = 0;

                if (dataGrid1[j, 0].ToString() == "True")
                {
                    Database.myreader = Database.GetExecuteReaderCommand("select Purchasecode from Vw_PurchaseOrder where  Itemcode = '"
                            + dataGrid1[j, 2].ToString() + "'");
                    if (Database.myreader.Read())
                        PurchaseCodeNo = Database.myreader[0].ToString();
                    Database.myreader.Close();

                    Database.myreader = Database.GetExecuteReaderCommand("select Discount from Vw_PurchaseOrder where Purchasecode = '"
                          + dataGrid1[j, 15].ToString() + "' and Itemcode = '" + dataGrid1[j, 2].ToString() + "'");
                    if (Database.myreader.Read())
                        DiscPer = Convert.ToDouble(Database.myreader[0].ToString());
                    Database.myreader.Close();

                    if (DiscPer > 0)
                        DiscAmt = ((Convert.ToDouble(ArrRate[j]) * DiscPer) / 100);

                    double total = (Convert.ToDouble(ArrRate[j]) - DiscAmt) * Convert.ToDouble(dataGrid1[j, 9].ToString());
                    TotalAmount += total + Convert.ToDouble(dataGrid1[j, 20].ToString())
                         + Convert.ToDouble(dataGrid1[j, 22].ToString()) + Convert.ToDouble(dataGrid1[j, 24].ToString());
                    // TotalAmount += (Convert.ToDouble(ArrRate[j]) - DiscAmt) * Convert.ToDouble(dataGrid1[j, 9].ToString());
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
        private void btnSave_Click_1(object sender, EventArgs e)
        {
            ArmRollPass("save");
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

            #region Check for Approval Of PO 13.06.2020
            for (int i = 0; i < checkedListBox1.CheckedItems.Count; i++)
            {
                string pono = checkedListBox1.CheckedItems[i].ToString();
                int rec = Convert.ToInt32(Database.GetExecuteNonQueryCommand_retrun("Select count(*) from PurchasePayment where PoSignal='#' and PurchaseCode='" + pono + "'"));
                if (rec > 0)
                {
                    #region Check for Internal Company name
                    int intrec = Convert.ToInt32(Database.GetExecuteNonQueryCommand_retrun("select dbo.[fn_Get_Ledger_InterCompany]('" + comboCompanyName.Text + "','" +
                        comboPartyName.Text + "','" + dateTimePicker1.Value.ToString("yyyy-MM-dd") + "')"));
                    if (intrec == 0)
                    {
                        MessageBox.Show("PO : " + pono + " is not approved");
                        return;
                    }
                    #endregion
                }
            }
            #endregion

            #region Bill date lock as per Voucher Type Lock In Accounts, 14.09.2020 Remove check as required to allow entry in Bill Date
            //if (!Utility.CheckAccountVoucherDateFreeze(dateTimeBill.Value, comboCompanyName.Text, "Purchase"))
            //{
            //    MessageBox.Show("This Bill date freezed");
            //    dateTimeBill.Focus();
            //    return;
            //}
            #endregion
            if (!mmCommonFunction.IsMSMEValidate(comboPartyName.Text))
            {
                MessageBox.Show("Please Update MSME Option in Vendor Master");
                return;
            }

            #region check with HSN and Netwt 27.09.2021
            for (int i = 0; i < TotalItemCount; i++)
            {
                if (dataGrid1[i, 0].ToString() == "True")
                {
                    #region check with HSN and Netwt
                    using (System.Data.SqlClient.SqlConnection con = new System.Data.SqlClient.SqlConnection(Utility.MaterialConnectionString))
                    {
                        con.Open();
                        string str = "select isNull(hsncode,''),deptt from item where itemcode = '" +
                       dataGrid1[i, 2].ToString() + "' and companyname ='" + comboCompanyName.Text + "'";

                        System.Data.SqlClient.SqlCommand command = new System.Data.SqlClient.SqlCommand(str, con);
                        System.Data.SqlClient.SqlDataReader reader = command.ExecuteReader();
                        if (reader.Read())
                        {
                            string st = Convert.ToString(reader[0]);
                            double Netwt = Utility.SafeConvertToDouble(dataGrid1[i, 25]);

                            if (st.Length == 0)
                            {
                                MessageBox.Show("Please mention HSN Code in Item :-" + dataGrid1[i, 1].ToString());
                                return;
                            }
                            if (st != dataGrid1[i, 26].ToString())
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
                    //    dataGrid1[i, 2].ToString() + "' and companyname ='" + comboCompanyName.Text + "'"));
                    //if (st.Length == 0)
                    //{
                    //    MessageBox.Show("Please mention HSN Code in Item :-" + dataGrid1[i, 1].ToString());
                    //    return;
                    //}
                    //else
                    //{
                    //    if (st != dataGrid1[i, 26].ToString())
                    //    {
                    //        ds.Tables["myDT"].Rows[i]["hsncode"] = st;
                    //    }
                    //}
                }
            }
            #endregion
            bool isAllow = false;

            int VenCnt = mmCommonFunction.VendorLedgerName(comboPartyName.Text, comboCompanyName.Text, dateTimePicker1.Value);
            if (VenCnt == 0)
            {
                MessageBox.Show("No Account Ledger Found for this Vendor.\nPlease Ask Account Dept to create Ledger for this Vendor");
                return;
            }

            if (textExice.Text == "Yes")
            {
                if ((textInwardExciseAmt.Text == "") || (textInwardExciseAmt.Text == "0"))
                {
                    MessageBox.Show("Please Enter Proper Excise Amount...");
                    return;
                }
            }
            #region 21.08.2020
            if (Database.OpenConnection(Utility.MaterialConnectionString))
            {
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
            diff();
            //if(textExice.Text == "Yes")
            //{
            //    if ((textInwardExciseAmt.Text == "") || (textInwardExciseAmt.Text == "0"))
            //    {
            //        MessageBox.Show("Please Enter Proper Excise Amount...");
            //        return;
            //    }
            //}

            if (textBillAmount.Text != "0")
            {
                if (!IsDiff)
                    MessageBox.Show("Negative Differance Amount Is not allowed.");
                else
                    isAllow = true;

                if (TxtEwayNo.Text.Length == 0 && dateTimePicker1.Value >= Convert.ToDateTime("2018-02-01 00:00:00"))//&& Utility.SafeConvertToDouble(textBillAmount.Text) >= 50000
                {
                    MessageBox.Show("Please Enter E-Way No");
                    return;
                }
            }
            else if (TxtEwayNo.Text.Length == 0 && dateTimePicker1.Value >= Convert.ToDateTime("2018-02-01 00:00:00")) //&& Utility.SafeConvertToDouble(textBillAmount.Text) >= 50000 && dateTimePicker1.Value >= Convert.ToDateTime("2018-02-01 00:00:00"))
            {
                MessageBox.Show("Please Enter E-Way No");
                return;
            }
            else if (txt_G_Inw_No.Text.Length == 0)
            {
                MessageBox.Show("Please Enter Gate Inward No ");
                return;
            }
            else if (textBillAmount.Text == "0")
            {
                isAllow = true;
            }
            if (isAllow)
            {
                if (textSpDutyAmount.Text == "")
                    textSpDutyAmount.Text = "0";
                #region 14.09.2020 Remove check as required to allow entry in Bill Date
                //if (dateTimeBill.Value >= dateTimePicker1.Value.AddDays(30) || dateTimeBill.Value <= dateTimePicker1.Value.AddDays(-30))
                //{
                //    MessageBox.Show("Pl fill proper bill date");
                //    return;
                //}
                #endregion
                if (textBillNo.Text.Length == 0)
                {
                    MessageBox.Show("Pl fill proper bill no");
                    return;
                }
                else if (textChallanNo.Text.Length == 0)
                {
                    MessageBox.Show("Pl fill proper Challan no");
                    return;
                }
                else if (TxtEwayNo.Text.Length == 0)
                {
                    MessageBox.Show("Pl fill proper Eway no");
                    return;
                }
                else if (dateTimeChallan.Value >= dateTimePicker1.Value.AddDays(30) || dateTimeChallan.Value <= dateTimePicker1.Value.AddDays(-30))
                {
                    MessageBox.Show("Pl fill proper Challan date");
                    return;
                }
                else if (textSpDutyName.Text == "" && Convert.ToDouble(textSpDutyAmount.Text) > 0)
                {
                    MessageBox.Show("Pl enter spceial duty name");
                }
                else if (IsNumeric(textRoundOff.Text) == false)
                    MessageBox.Show("Please enter  proper round off value");
                else
                {

                    int x = 0;

                    bool IsFault = false;
                    bool ISAvailInDatabse = false;
                    int StoreInwardsIndex = 0;
                    double PendingQty = 0;
                    int SelectItem = 0;
                    bool IsAvail = false;
                    bool IsVaildDate = false;
                    bool IsFreezDate = false;
                    bool isoverqty = false;
                    DateTime LastDate = new DateTime();
                    if (Database.OpenConnection(Utility.MaterialConnectionString))
                    {
                        //dbo.ufn_TrimLeadingCharacters(dbo.ufn_TrimTrailingCharacters(Rtrim(Ltrim(billno)),'.'),'0')
                        Database.myreader = Database.GetExecuteReaderCommand("select * from storeinwardspayment with(nolock) where partyname = '"
                            + comboPartyName.Text + "' and  (billno= '" + textBillNo.Text + "' and len(billno)>0) and yr = '" + comboYear.Text + "' and cancel = ''");
                        if (Database.myreader.Read())
                        {
                            MessageBox.Show("Bill No is already inwarded,Please mention another BillNo");
                            IsAvail = true;
                        }
                        Database.myreader.Close();

                        if (!IsAvail)
                        {
                            //dbo.ufn_TrimLeadingCharacters(dbo.ufn_TrimTrailingCharacters(Rtrim(Ltrim(challanno)),'.'),'0')
                            Database.myreader = Database.GetExecuteReaderCommand("select * from storeinwardspayment with(nolock) where partyname = '"
                                + comboPartyName.Text + "' and  (challanno= '" + textChallanNo.Text + "' and len(challanno)>0) and yr = '"
                                + comboYear.Text + "' and cancel = ''");
                            if (Database.myreader.Read())
                            {
                                MessageBox.Show("Challan No is already inwarded,Please mention another ChallanNo");
                                //IsAvail = true;
                            }
                            Database.myreader.Close();
                        }


                        DateTime FreezDate = new DateTime();

                        Database.myreader = Database.GetExecuteReaderCommand("select sysdate from storeinwardspayment with(nolock) where companyname = '"
                            + comboCompanyName.Text + "' and Yr='" + comboYear.Text + "' order by srno desc"); //11.04.2022 for allow previous year entry until dates are not freze after year change
                        if (Database.myreader.Read())
                            LastDate = (DateTime)Database.myreader[0];
                        Database.myreader.Close();

                        Database.myreader = Database.GetExecuteReaderCommand("select sysdate from freezemrn with(nolock) where companyname = '"
                            + comboCompanyName.Text + "' order by sysdate desc");
                        if (Database.myreader.Read())
                            FreezDate = (DateTime)Database.myreader[0];
                        Database.myreader.Close();

                        if (LastDate > dateTimePicker1.Value)
                            IsVaildDate = true;

                        if (FreezDate > dateTimePicker1.Value)
                            IsFreezDate = true;


                        Database.Closeconnection();
                    }
                    if (!IsAvail)
                    {

                        {
                            if (textVehicalNo.Text == "")
                            {
                                MessageBox.Show("Please enter Vehical No");
                                return;
                            }
                            else if (comboPartyName.Text == "")
                            {
                                MessageBox.Show("Please enter Party Name");
                                return;
                            }
                            else if (textChallanNo.Text == "")
                            {
                                MessageBox.Show("Please enter Challan No");
                                return;
                            }
                            else if (comboTransportName.Text == "")
                            {
                                MessageBox.Show("Please Enter Transport Name");
                                return;
                            }
                            else if (comboReportType.Text == "")
                            {
                                MessageBox.Show("Please Enter value in Report Type");
                                return;
                            }
                            else if (comboCategory.Text == "")
                            {
                                MessageBox.Show("Please Enter value in Category");
                                return;
                            }
                            else if (comboSubCategory.Text == "")
                            {
                                MessageBox.Show("Please Enter value in subcategory");
                                return;
                            }
                            else if (textBillNo.Text == "")
                            {
                                MessageBox.Show("Please Enter value in Bill No");
                                return;
                            }
                            else if (comboDeptt.Text == "")
                            {
                                MessageBox.Show("Please Enter Deptt Name");
                        if (comboMRNGodown == null || comboMRNGodown.Text.Trim().Length == 0)
                        {
                            MessageBox.Show("Please select godown"); // MRN-GODOWN
                            return;
                        }
                                return;
                            }
                            if (IsVaildDate)
                                MessageBox.Show("Inward Date should be greater than last entered Inward(MRN) Date " + LastDate + "");
                            else if (IsFreezDate)
                                MessageBox.Show("Date is already freezed Select another one");
                            else
                            {
                                try
                                {
                                    string value = "";
                                    string BLDate = "";
                                    if (dateBLDate.Checked)
                                        BLDate = dateBLDate.Value.ToString(mmCommonFunction.ERPDBDateSettings());
                                    else
                                        BLDate = "";
                                    if (Database.OpenConnection(Utility.MaterialConnectionString))
                                    {
                                        Database.myreader = Database.GetExecuteReaderCommand("select top 1 srno from StoreInwardspayment with(nolock) where companyname = '"
                                         + comboCompanyName.Text + "' and yr = '" + comboYear.Text + "' order by SrNo desc");
                                        if (Database.myreader.Read())
                                        {
                                            Prefix = Database.myreader["SrNo"].ToString();
                                            ISAvailInDatabse = true;
                                        }
                                        Database.myreader.Close();


                                        Database.myreader = Database.GetExecuteReaderCommand("select top 1 SIIndex from StoreInwards order by Siindex desc");
                                        if (Database.myreader.Read())
                                            StoreInwardsIndex = Convert.ToInt32(Database.myreader["SIIndex"].ToString());
                                        Database.myreader.Close();



                                        Database.myreader = Database.GetExecuteReaderCommand("select IndentCode from FactoryInfo with(nolock) where Name ='"
                                           + comboCompanyName.Text + "'");
                                        if (Database.myreader.Read())
                                            value = Database.myreader[0].ToString();
                                        Database.myreader.Close();


                                        Database.Closeconnection();
                                    }

                                    if (ISAvailInDatabse)
                                    {
                                        Prefix = Prefix.Substring(Prefix.LastIndexOf("/") + 1);
                                        Utility.IncreaseValueByone(ref Prefix);
                                        Prefix = value + "/" + comboYear.Text + "/" + Prefix;
                                    }
                                    else
                                        Prefix = value + "/" + comboYear.Text + "/" + "SII00001";

                                    StoreInwardsIndex = StoreInwardsIndex + 1;
                                    ///////////////////////////////////


                                    for (int i = 0; i < TotalItemCount; i++)
                                    {
                                        if (dataGrid1[i, 0].ToString() == "True")
                                        {
                                            PendingQty = Convert.ToDouble(dataGrid1[i, 6]) - Convert.ToDouble(dataGrid1[i, 9].ToString()); //Pendingqty- Acceptedqty

                                            #region Check with Item's Tolerance variable for Tolerance limit check by raj 17-12-2019
                                            double dblTolerance = 0;// mmCommonFunction.ItemTolerance(dataGrid1[i, 2].ToString(), comboCompanyName.Text);
                                            //check tolerance in Selected PO 19-03-2020
                                            if (Database.OpenConnection(Utility.MaterialConnectionString))
                                            {
                                                dblTolerance = Utility.SafeConvertToDouble(Database.GetExecuteNonQueryCommand_retrun("Select isnull(Tolerance,0) from MaterialProcessing.dbo.FinalQuotation where PurchaseCode='" +
                                                    dataGrid1[i, 15].ToString() + "' and itemcode='" + dataGrid1[i, 2].ToString() + "'"));

                                                if (dblTolerance == 0)
                                                    dblTolerance = mmCommonFunction.ItemTolerance(dataGrid1[i, 2].ToString(), comboCompanyName.Text);


                                                dblTolerance = Math.Round(dblTolerance / 100, 3);



                                                if (Convert.ToDouble(dataGrid1[i, 9].ToString()) >
                                                    (Convert.ToDouble(dataGrid1[i, 6]) + (dblTolerance * Convert.ToDouble(dataGrid1[i, 5]))))
                                                {
                                                    isoverqty = true;
                                                    break;
                                                }
                                            }
                                            //End by raj 19-03-2020
                                            #endregion


                                            ////if (Convert.ToDouble(dataGrid1[i, 9].ToString()) > (Convert.ToDouble(dataGrid1[i, 6]) + (.1 * Convert.ToDouble(dataGrid1[i, 5]))))
                                            //if (Convert.ToDouble(dataGrid1[i, 9].ToString()) > (Convert.ToDouble(dataGrid1[i, 6])))
                                            //{
                                            //    isoverqty = true;
                                            //}
                                            SelectItem += 1;
                                        }
                                    }



                                    if (isoverqty)
                                    {
                                        MessageBox.Show("Accepted Qty is more than Pending Qty");
                                    }
                                    else
                                    {

                                        if (SelectItem <= 0 && !IsFault)
                                            MessageBox.Show("Please select at Least One Item");
                                        else
                                        {
                                            if (!IsFault)
                                            {
                                                DialogResult drs = MessageBox.Show("Do u really want to Inwards Store Entry " + Prefix, "Store Inwards",
                                                                                    MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                                                if (drs.CompareTo(DialogResult.Yes) == 0)
                                                {
                                                    ArrayList ArrPurchasecode = new ArrayList();
                                                    for (int i = 0; i < checkedListBox1.CheckedItems.Count; i++)
                                                        ArrPurchasecode.Add(checkedListBox1.Items[i].ToString());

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
                                                        textMRNo.Text = MRNo;
                                                        string CombinePONo = "";
                                                        for (int i = 0; i < checkedListBox1.CheckedItems.Count; i++)
                                                            CombinePONo = CombinePONo + checkedListBox1.Items[i].ToString();

                                                        Database.BeginTransaction();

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
                                                            dateForm = dateTimeForm.Value.ToString("yyyy-MM-dd");
                                                        }

                                                        Database.GetExecuteNonQueryCommand("insert into storeinwardspayment (SrNo,PONo ,PartyName ,Deptt ,sysdate ,DorofBill ,VehicalNo ,BillNo ,TransportName ,LRNoDate ,ChallanNo ,MRNo ,Other ,Remarks ,CompanyName ,LoginName ,Yr ,ChallanDate ,Frieght ,PkgFwd ,OtherChg ,BillAMount ,SupplierName ,ExcisePerc ,EduCessPerc ,HiEduCessPerc ,VatPerc ,AddVatPerc ,ExciseAmount ,EduCessAmount ,HiEduCessAmount ,VatAmount ,AddVatAmount ,InwardVatType ,ReportType ,DiscAmt ,DiscAmt1 ,InsuranceAmt ,SpDutyName ,SpDutyAmt ,CombinePONo ,IndentNo ,Note ,BatchNo ,Cancel ,CourierDate ,SendTo ,BillDate ,TaxInvoice ,FormToIssue ,TypeofForm ,FormNo ,FormDate ,Cenvat ,Category ,SubCategory ,Categoryseries ,categorySeriesNo ,Billofladingnumber ,BillofEntryNumber,FOBValue,CIFValue,additionalduty,servicetax,purchaseledger,purchasetype,ExpenseHead,PaymentTerms,BLdate,RoundOff,Gate_Inward_No,Gate_Inward_Date,EWayNo,EWayDt,TDSAmt,GodownName) values('"
                                                                + Prefix + "','" + CombinePONo + "','" + comboPartyName.Text.Trim() +
                                                                "','" + comboDeptt.Text + "','" + dateTimePicker1.Value.ToString("yyyy-MM-dd")
                                                                + "','" + textDorOfBill.Text + "','" + textVehicalNo.Text
                                                                + "','" + textBillNo.Text + "','" + comboTransportName.Text
                                                                + "','" + textLRNoDate.Text + "','" + textChallanNo.Text
                                                                + "','" + textMRNo.Text + "','" + textOther.Text
                                                                + "','" + textRemarks.Text + "','" + comboCompanyName.Text
                                                                + "','" + FrmMain.UserName + "','" + comboYear.Text
                                                                + "','" + dateTimeChallan.Value.ToString("yyyy-MM-dd") + "'," + textFrieght.Text
                                                                + "," + textPkg.Text + "," + textOtherCharge.Text
                                                                + "," + textBillAmount.Text + ",'" + comboPartyName.Text.Trim()
                                                                + "'," + textInwardExcisePer.Text + "," + textInwardEduCessPer.Text
                                                                + "," + textInwardHiEduPer.Text + "," + textInwardVatPer.Text
                                                                + "," + textInwardAddVatPer.Text + "," + textInwardExciseAmt.Text
                                                                + "," + textInwardEduCessAmt.Text + "," + textInwardHiEduAmt.Text
                                                                + "," + textInwardVatAmt.Text + "," + textInwardAddVatAmt.Text
                                                                + ",'" + comboInwardType.Text + "','" + comboReportType.Text
                                                                + "'," + textDiscAmt.Text + "," + textDisc1Amt.Text
                                                                + "," + textInsuranceAmount.Text + ",'" + textSpDutyName.Text
                                                                + "'," + textSpDutyAmount.Text + ",'" + CombinePONo + "','','" + textNote.Text
                                                                + "','" + textBatchNo.Text + "','','','','" + dateTimeBill.Value.ToString("yyyy-MM-dd")
                                                                + "','" + TaxInvoice + "','" + FormToIssue + "','" + TypeofForm
                                                                + "','" + FormNo + "','" + dateForm + "','','" +
                                                                comboCategory.Text + "','" + comboSubCategory.Text + "','" + series
                                                                + "'," + seriesno + ",'" + textBillofLadingNumber.Text
                                                                + "','" + textBillofEntryNumber.Text
                                                                + "','" + textFOBValue.Text
                                                                + "','" + textCIFValue.Text + "'," + textAdditionalDuty.Text
                                                                + "," + textServiceTax.Text + ",'','','"
                                                                + comboExpenseHead.Text + "','" + comboPaymentTerms.Text + "','"
                                                                + BLDate + "'," + textRoundOff.Text + ",'" + txt_G_Inw_No.Text + "','"
                                                                + dtp_G_Inw_Date.Value.ToString("yyyy-MM-dd") + "','" + TxtEwayNo.Text + "','"
                                                                + dtpEway.Value.ToString("yyyy-MM-dd") + "'," + Utility.SafeConvertToDouble(txtTDS.Text) + ",'" + MRNGodownSql() + "')"); // MRN-GODOWN

                                                        Database.GetExecuteNonQueryCommand("update storeinwardspayment set BLDate = Null where srno = '"
                                                          + Prefix + "' and BLdate = '01/01/1900' ");
                                                    }
                                                    for (int i = 0; i < TotalItemCount; i++)
                                                    {
                                                        if (dataGrid1[i, 0].ToString() == "True")
                                                        {
                                                            // string PurchaseCodeNo = "";


                                                            double DiscPer = 0;
                                                            double ExcisePer = 0;
                                                            double VatPer = 0;
                                                            double TotalRates = 0;
                                                            double DiscAmt = 0;
                                                            ArrayList ArrDiscAmt = new ArrayList();
                                                            for (int j = 0; j < TotalItemCount; j++)
                                                            {
                                                                DiscAmt = 0;
                                                                if (dataGrid1[j, 0].ToString() == "True")
                                                                {
                                                                    //Database.myreader = Database.GetExecuteReaderCommand("select Purchasecode from Vw_PurchaseOrder where  Itemcode = '"
                                                                    //        + dataGrid1[j, 2].ToString() + "'");
                                                                    //if (Database.myreader.Read())
                                                                    //    PurchaseCodeNo = Database.myreader[0].ToString();
                                                                    //Database.myreader.Close();


                                                                    Database.myreader = Database.GetExecuteReaderCommand("select Discount from Vw_PurchaseOrder where Purchasecode = '"
                                                                          + dataGrid1[j, 15].ToString() + "' and Itemcode = '" + dataGrid1[j, 2].ToString() + "' and transid=" + dataGrid1[j, 16].ToString() + "");
                                                                    if (Database.myreader.Read())
                                                                        DiscPer = Math.Round(Convert.ToDouble(Database.myreader[0].ToString()), 6);
                                                                    Database.myreader.Close();

                                                                    if (DiscPer > 0)
                                                                        DiscAmt = Math.Round(((Convert.ToDouble(ArrRate[j]) * DiscPer) / 100), 4);
                                                                    //TotalRates += (Convert.ToDouble(ArrRate[j]) - DiscAmt) * Convert.ToDouble(dataGrid1[j, 9].ToString());

                                                                    double total = (Convert.ToDouble(ArrRate[j]) - DiscAmt) * Convert.ToDouble(dataGrid1[j, 9].ToString());
                                                                    TotalRates += total + Convert.ToDouble(dataGrid1[j, 20].ToString())
                                                                         + Convert.ToDouble(dataGrid1[j, 22].ToString()) + Convert.ToDouble(dataGrid1[j, 24].ToString());
                                                                }

                                                                ArrDiscAmt.Add(DiscAmt.ToString());

                                                            }


                                                            DiscPer = 0;
                                                            DiscAmt = 0;

                                                            Database.myreader = Database.GetExecuteReaderCommand("select Discount from Vw_PurchaseOrder where Purchasecode = '"
                                                                           + dataGrid1[i, 15].ToString()
                                                                           + "' and Itemcode = '" + dataGrid1[i, 2].ToString() + "' and transid=" + dataGrid1[i, 16].ToString() + "");
                                                            while (Database.myreader.Read())
                                                                DiscPer = Math.Round(Convert.ToDouble(Database.myreader[0].ToString()), 6);
                                                            Database.myreader.Close();

                                                            if (DiscPer > 0)
                                                                DiscAmt = Math.Round(((Convert.ToDouble(dataGrid1[i, 13].ToString()) * DiscPer) / 100), 4);



                                                            double TotalRate = Convert.ToDouble(ArrRate[i]);
                                                            //DiscAmt = 0;
                                                            double ExciseAmt = 0;
                                                            double VatAmt = 0;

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

                                                            if (TotalRates > 0)
                                                                TotalRate = (BillAmount
                                                                              * (Convert.ToDouble(ArrRate[i].ToString()) - Convert.ToDouble(ArrDiscAmt[i].ToString()))) / TotalRates;



                                                            //if (Convert.ToDouble(dataGrid1[i, 7]) < Convert.ToDouble(dataGrid1[i, 8]))
                                                            //    dataGrid1[i, 6] = Convert.ToDouble(dataGrid1[i, 6]) - Convert.ToDouble(dataGrid1[i, 7]);
                                                            //else
                                                            //    dataGrid1[i, 6] = Convert.ToDouble(dataGrid1[i, 6]) - Convert.ToDouble(dataGrid1[i, 8]);

                                                            PendingQty = Convert.ToDouble(dataGrid1[i, 6]) - Convert.ToDouble(dataGrid1[i, 9]);

                                                            string ItemName = dataGrid1[i, 1].ToString();
                                                            if (ItemName.Contains("'"))
                                                                ItemName = ItemName.Replace("'", "''");


                                                            bool Isavail = Database.GetExecuteNonQueryCommand("insert into storeinwards(SrNo,PONo,SysDate,ItemName,ItemCode,ChallanQty,RecdQty,Unit,ReportType,OrderQty,PendingQty,SIIndex,IndentSubCode,Rate,Amount,LoginName,"
                                                                + "IssuedQty,DiscPer,ExcisePer,VatPer,DiscAmt,ExciseAmt,VatAmt,remarks,purpose,AcceptedQty,companyname,itemamount,itemexciseamount,Commodity,Purchasetransid,storecode,AdvlicenseNo,Qtypcs,CGSTPer,CGSTAMount,SGSTPer,SGSTAmount,IGSTPer,IGSTAmount,Netwt,HSNCODE) values('"
                                                              + Prefix + "','" + dataGrid1[i, 15].ToString() + "','" + dateTimePicker1.Value.ToString("yyyy-MM-dd") + "','"
                                                              + ItemName + "','" + dataGrid1[i, 2].ToString() + "',"
                                                              + GridNum(i, 7) + "," + GridNum(i, 8)
                                                              + ",'" + dataGrid1[i, 4].ToString() + "','" + comboReport.Text
                                                              + "'," + GridNum(i, 5)
                                                              + "," + PendingQty.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," + StoreInwardsIndex
                                                              + ",'" + dataGrid1[i, 14].ToString()
                                                              + "'," + GridNum(i, 13) + "," + TotalRate.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                                              + ",'" + FrmMain.UserName + "'," + GridNum(i, 8)
                                                              + "," + DiscPer + "," + ExcisePer + ","
                                                              + VatPer + "," + DiscAmt + "," + ExciseAmt + "," + VatAmt +
                                                              ",'" + dataGrid1[i, 11].ToString() + "','"
                                                              + dataGrid1[i, 10].ToString() + "'," + GridNum(i, 9)
                                                              + ",'" + comboCompanyName.Text + "',0,0,'','"
                                                              + dataGrid1[i, 16].ToString() + "','','" + dataGrid1[i, 17].ToString() + "',"
                                                              + Utility.SafeConvertToDouble(dataGrid1[i, 18]).ToString(System.Globalization.CultureInfo.InvariantCulture) + ","
                                                              + GridNum(i, 19) + ","
                                                              + GridNum(i, 20) + ","
                                                              + GridNum(i, 21) + ","
                                                              + GridNum(i, 22) + ","
                                                              + GridNum(i, 23) + ","
                                                              + GridNum(i, 24) + ","
                                                              + GridNum(i, 25) + ","
                                                              + Utility.SafeConvertToDouble(dataGrid1[i, 26].ToString()).ToString(System.Globalization.CultureInfo.InvariantCulture)
                                                              + ")");

                                                            if (Isavail)
                                                            {
                                                                x = 1;
                                                                dataGrid1[i, 6] = Convert.ToDouble(dataGrid1[i, 6]) - Convert.ToDouble(dataGrid1[i, 9]);

                                                            }

                                                            /// update Stock in hand in Item Table
                                                            //StockInHand = GetStock_Item(dataGrid1[i, 2].ToString());
                                                            double qty = Convert.ToDouble(dataGrid1[i, 9].ToString());
                                                            //StockInHand = StockInHand + qty;//Convert.ToInt32(dataGrid1[i, 9].ToString());

                                                            PostMRNQty(dataGrid1[i, 2].ToString(), qty, dataGrid1[i, 12].ToString(), LineGodownAt(i));
                                                            SaveLineGodown(Prefix, dataGrid1[i, 2].ToString(), dataGrid1[i, 14].ToString(), LineGodownAt(i));
                                                            StoreInwardsIndex = StoreInwardsIndex + 1;
                                                            UpdatePendingQty_FinalQuotation_Itemcode(dataGrid1[i, 15].ToString(), PendingQty, ArrItemCode[i].ToString(), Convert.ToInt32(dataGrid1[i, 16].ToString()));

                                                        }
                                                    }
                                                }

                                                // Fill Value in StoreInwardsPayment Table
                                                if (x > 0)
                                                {
                                                    Database.CommitTransaction();
                                                    Database.Closeconnection();
                                                    //DebitNote(Prefix, StoreInwardsIndex);
                                                    MessageBox.Show("Inwards No is generated for this Inwards " + Prefix + "\n\nMRN No:" + textMRNo.Text);
                                                    //ADD INTO APPROVAL LIST
                                                    if (textStoreInwards.Text.Length > 0)
                                                        mmCommonFunction.AllocateMRNApproval(comboCompanyName.Text, textMRNo.Text, textStoreInwards.Text, dateTimePicker1.Value);

                                                    dt.Rows.Clear();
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
                                                    textChallanNo.Text = "";
                                                    textRemarks.Text = "";

                                                    textVehicalNo.Text = "";
                                                    textNote.Text = "";
                                                    comboTransportName.Text = "";
                                                    comboExpenseHead.Text = "";
                                                    textRemarks.Text = "";
                                                    txt_G_Inw_No.Text = "";
                                                    dtp_G_Inw_Date.Value = DateTime.Today;
                                                    TxtEwayNo.Text = "";
                                                    dtpEway.Value = DateTime.Today;
                                                    checkedListBox1.Items.Clear();
                                                    ArrItemCode.Clear();
                                                    ArrRate.Clear();

                                                    Utility.UserInformation("Save ", "Inwards No is generated for this Inwards " + Prefix
                                                          + "against purchase order ");

                                                }


                                            }
                                        }

                                    }
                                }
                                catch (Exception ex)
                                {
                                    Database.RollBackTransaction();
                                    ErrorMessageBox.Show(ex);
                                }
                            }
                        }
                    }
                }
            }
        }

        private void checkedListBox1_SelectedIndexChanged_1(object sender, EventArgs e)
        {
            try
            {
                int count = 0;
                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    string firmname = "";

                    if (btnUpdate.Enabled == true)
                    {
                        dt.Rows.Clear();
                        ArrItemCode.Clear();
                        ArrRate.Clear();

                        Database.myreader = Database.GetExecuteReaderCommand("select Vw_StoreInwards.*,(finalquotation.Rate -(finalquotation.Rate * finalquotation.Discount /100)) 'PoRate' from Vw_StoreInwards inner join finalquotation on finalquotation.transid = Vw_StoreInwards.purchasetransid  where SrNo = '"
                                  + textStoreInwards.Text + "'");
                        while (Database.myreader.Read())
                        {

                            DataRow dr;
                            dr = dt.NewRow();
                            dr[0] = "True";
                            dr[2] = Database.myreader["ItemName"].ToString();
                            dr[1] = Database.myreader["ItemCode"].ToString();
                            dr[4] = Database.myreader["Unit"].ToString();
                            dr[3] = Database.myreader["OrderQty"].ToString();
                            dr[5] = Database.myreader["PendingQty"].ToString();
                            dr[6] = Database.myreader["ChallanQty"].ToString();
                            dr[7] = Database.myreader["RecdQty"].ToString();
                            dr[8] = Database.myreader["AcceptedQty"].ToString();
                            dr[9] = Database.myreader["Purpose"].ToString();
                            dr[10] = Database.myreader["Expr1"].ToString();
                            dr[12] = Database.myreader["PoRate"].ToString();
                            dr[13] = Database.myreader["indentsubcode"].ToString();
                            dr[15] = Database.myreader["purchasetransid"].ToString();
                            dr[14] = Database.myreader["PONo"].ToString();
                            dr[17] = Database.myreader["Qtypcs"].ToString();


                            dr[18] = Database.myreader["CGSTPer"].ToString();
                            dr[19] = Database.myreader["CGSTAMount"].ToString();
                            dr[20] = Database.myreader["SGSTPer"].ToString();
                            dr[21] = Database.myreader["SGSTAmount"].ToString();
                            dr[22] = Database.myreader["IGSTPer"].ToString();
                            dr[23] = Database.myreader["IGSTAmount"].ToString();
                            dr["NETWT"] = Database.myreader["NETWT"].ToString();
                            dr["HSNCODE"] = Database.myreader["HSNCODE"].ToString();
                            ArrRate.Add(Database.myreader["Rate"].ToString());
                            dt.Rows.Add(dr);
                            count = count + 1;
                            ArrItemCode.Add(Database.myreader["Itemcode"].ToString());
                            //  textIndentNo.Text = Database.myreader["Expr1"].ToString();
                        }
                        dataGrid1.DataMember = "myDT";
                        dataGrid1.DataSource = ds;
                        Database.myreader.Close();

                        TotalItemCount = count;
                        Database.Closeconnection();

                    }
                    else
                    {
                        string category = "";
                        string subcategory = "";
                        string paymentterms = "";
                        bool ispaymentterms = false;
                        string categorycheck = "";
                        bool iscategorycheck = false;
                        ArrayList ArrPurchasecode = new ArrayList();
                        ArrayList ArrIndex = new ArrayList();
                        for (int i = 0; i < checkedListBox1.CheckedItems.Count; i++)
                        {
                            if (i == 0)
                            {
                                Database.myreader = Database.GetExecuteReaderCommand("select ltrim(rtrim(Purchasecategory)),ltrim(rtrim(payment)) from Purchasepayment where purchasecode = '"
                            + checkedListBox1.CheckedItems[i].ToString() + "'");
                                if (Database.myreader.Read())
                                {
                                    categorycheck = Database.myreader[0].ToString();
                                    paymentterms = Database.myreader[1].ToString();
                                }
                                Database.myreader.Close();
                                ArrPurchasecode.Add(checkedListBox1.CheckedItems[i].ToString());
                            }
                            else
                            {
                                iscategorycheck = false;
                                ispaymentterms = false;
                                Database.myreader = Database.GetExecuteReaderCommand("select Purchasecategory from Purchasepayment where purchasecode = '"
                           + checkedListBox1.CheckedItems[i].ToString() + "' and ltrim(rtrim(Purchasecategory)) ='" + categorycheck + "'");
                                if (Database.myreader.Read())
                                    iscategorycheck = true;
                                Database.myreader.Close();

                                Database.myreader = Database.GetExecuteReaderCommand("select Payment from Purchasepayment where purchasecode = '"
                           + checkedListBox1.CheckedItems[i].ToString() + "' and ltrim(rtrim(payment)) ='" + paymentterms + "'");
                                if (Database.myreader.Read())
                                    ispaymentterms = true;
                                Database.myreader.Close();
                                if (iscategorycheck)
                                {
                                    if (ispaymentterms)
                                    {
                                        ArrPurchasecode.Add(checkedListBox1.CheckedItems[i].ToString());
                                    }
                                    else
                                    {
                                        MessageBox.Show("You are not able to select two differnt Payment terms po in one :- Contact to Purchase deptt");

                                        //checkedListBox1.SetItemChecked(i, false);
                                        ArrIndex.Add(checkedListBox1.Items.IndexOf(checkedListBox1.CheckedItems[i].ToString()));

                                        //this.checkedListBox1.SetItemCheckState(checkedListBox1.Items.IndexOf(checkedListBox1.CheckedItems[i].ToString()), CheckState.Unchecked);
                                        // checkedListBox1.SetSelected(i, false);

                                    }
                                }
                                else
                                {
                                    MessageBox.Show("You are not able to select two differnt category PO in one ");

                                    //checkedListBox1.SetItemChecked(i, false);
                                    ArrIndex.Add(checkedListBox1.Items.IndexOf(checkedListBox1.CheckedItems[i].ToString()));

                                    //this.checkedListBox1.SetItemCheckState(checkedListBox1.Items.IndexOf(checkedListBox1.CheckedItems[i].ToString()), CheckState.Unchecked);
                                    // checkedListBox1.SetSelected(i, false);

                                }
                            }
                        }
                        for (int j = 0; j < ArrIndex.Count; j++)
                            this.checkedListBox1.SetItemCheckState(Convert.ToInt32(ArrIndex[j].ToString()), CheckState.Unchecked);
                        dt.Rows.Clear();
                        ArrItemCode.Clear();
                        ArrRate.Clear();

                        double exrate = 1;
                        bool isfind = false;
                        for (int i = 0; i < ArrPurchasecode.Count; i++)
                        {
                            string type = "";
                            string currency = "";
                            Database.myreader = Database.GetExecuteReaderCommand("select * from purchasepayment where purchasecode = '"
                                + ArrPurchasecode[i].ToString() + "'");
                            if (Database.myreader.Read())
                            {
                                textExDuty.Text = Database.myreader["exciseper"].ToString();
                                textVat.Text = Database.myreader["VatPer"].ToString();
                                textEduCess.Text = Database.myreader["EduCessPer"].ToString();
                                textHiEduCess.Text = Database.myreader["HiEduCessPer"].ToString();
                                textAddVat.Text = Database.myreader["AddVatPer"].ToString();
                                comboTaxType.Text = Database.myreader["VatType"].ToString();
                                type = Database.myreader["PurchaseCategory"].ToString();
                                comboPaymentTerms.Text = Database.myreader["payment"].ToString();
                                currency = Database.myreader["currency"].ToString();
                                //category = Database.myreader["category"].ToString();
                                //subcategory = Database.myreader["subcategory"].ToString();
                                comboDeptt.Text = Database.myreader["depttname"].ToString();
                                textExice.Text = Database.myreader["ExiceCheck"].ToString();

                            }
                            Database.myreader.Close();

                            if (!isfind)
                            {
                                if (chkExport.Checked)
                                    Database.myreader = Database.GetExecuteReaderCommand("select Dollar,Pound,Euro,CHF from Despatch..currency where ('" + dateBLDate.Value.ToString("yyyy-MM-dd") + "'  between sysdate and todate ) or ('" + dateBLDate.Value.ToString("yyyy-MM-dd") + "' >= sysdate and todate is NULL) ");
                                else
                                    Database.myreader = Database.GetExecuteReaderCommand("select Dollar,Pound,Euro,CHF from Despatch..currencyimport where ('" + dateBLDate.Value.ToString("yyyy-MM-dd") + "'  between sysdate and todate ) or ('" + dateBLDate.Value.ToString("yyyy-MM-dd") + "' >= sysdate and todate is NULL) ");

                                //  Database.myreader = Database.GetExecuteReaderCommand("select Dollar,Pound,Euro from Despatch..currencyimport where ('" + dateTimePicker1.Value.ToString("yyyy-MM-dd") + "'  between sysdate and todate ) or ('" + dateTimePicker1.Value.ToString("yyyy-MM-dd") + "' >= sysdate and todate is NULL) ");
                                if (Database.myreader.Read())
                                {
                                    if (currency == "EURO")
                                        exrate = Convert.ToDouble(Database.myreader[2].ToString());
                                    else if (currency == "GBP")
                                        exrate = Convert.ToDouble(Database.myreader[1].ToString());
                                    else if (currency == "USD")
                                        exrate = Convert.ToDouble(Database.myreader[0].ToString());
                                    else
                                        exrate = 1;
                                    isfind = true;
                                }
                                Database.myreader.Close();
                            }

                            Database.myreader = Database.GetExecuteReaderCommand("select *,Rate * " + exrate + " 'Newrate',Firmname,unit  from  finalquotation where" +
                                                           " purchasecode ='" + ArrPurchasecode[i].ToString() + "'");

                            while (Database.myreader.Read())
                            {

                                DataRow dr;
                                dr = dt.NewRow();
                                dr[0] = 0;
                                dr[1] = Database.myreader["ItemCode"].ToString();
                                dr[2] = Database.myreader["ItemDesc"].ToString();
                                dr[4] = Database.myreader["Unit"].ToString();
                                dr[3] = Database.myreader["Qty"].ToString();
                                dr[5] = Database.myreader["PendingQty"].ToString();
                                dr[6] = "";
                                dr[7] = "";
                                dr[8] = "";
                                dr[9] = "";
                                dr[10] = "";
                                dr[11] = Database.myreader["unit"].ToString();
                                ArrRate.Add(Database.myreader["Newrate"].ToString());
                                dr[12] = Database.myreader["Newrate"].ToString();
                                dr[13] = "";
                                dr[14] = Database.myreader["purchasecode"].ToString();
                                dr[15] = Database.myreader["transid"].ToString();
                                dr[16] = "0";

                                dr[18] = Database.myreader["CGSTPer"].ToString();
                                dr[19] = Database.myreader["CGSTAmount"].ToString();
                                dr[20] = Database.myreader["SGSTPer"].ToString();
                                dr[21] = Database.myreader["SGSTAmount"].ToString();
                                dr[22] = Database.myreader["IGSTPer"].ToString();
                                dr[23] = Database.myreader["IGSTAmount"].ToString();
                                dr["NETWT"] = 0;
                                dr["HSNCODE"] = Utility.SafeConvertToDouble(Database.myreader["HSNCODE"].ToString());
                                dt.Rows.Add(dr);
                                count = count + 1;
                                ArrItemCode.Add(Database.myreader["Itemcode"].ToString());
                                firmname = Database.myreader["FirmName"].ToString();

                            }

                            dataGrid1.DataMember = "myDT";
                            dataGrid1.DataSource = ds;
                            Database.myreader.Close();

                            comboCategory.Items.Clear();
                            comboCategory.Text = "";
                            comboSubCategory.Items.Clear();
                            comboSubCategory.Items.Clear();
                            Database.myreader = Database.GetExecuteReaderCommand("select distinct(MRNCategory) from PurchaseMRNCategorylInk where category = '" + type + "'");
                            while (Database.myreader.Read())
                            {
                                comboCategory.Items.Add(Database.myreader[0].ToString());
                            }
                            Database.myreader.Close();


                            Database.myreader = Database.GetExecuteReaderCommand("select distinct(MRNSubCategory) from PurchaseMRNCategorylInk where category = '" + type + "' order by MRNSubCategory desc");
                            while (Database.myreader.Read())
                            {
                                comboSubCategory.Items.Add(Database.myreader[0].ToString());
                            }
                            Database.myreader.Close();

                            if (comboCategory.Items.Count > 0)
                                comboCategory.SelectedIndex = 0;
                            if (comboCategory.Text == "RAW MATERIAL")
                                comboCategory.Items.Add("SALES RETURN");

                            if (comboSubCategory.Items.Count > 0)
                                comboSubCategory.SelectedIndex = 0;

                            TotalItemCount = count;
                        }
                        Database.Closeconnection();
                    }
                }
            }
            catch (Exception ex)
            {
                ErrorMessageBox.Show(ex);
            }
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
                        if (dataGrid1[i, 0].ToString() == "True")
                        {
                            totalBasic += Convert.ToDouble(dataGrid1[i, 13].ToString());
                            if (Convert.ToDouble(dataGrid1[i, 8].ToString()) > Convert.ToDouble(dataGrid1[i, 9].ToString()))
                                IsApplicableDebitNote = true;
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
                                if (dataGrid1[i, 0].ToString() == "True" && (Convert.ToDouble(dataGrid1[i, 8].ToString()) > Convert.ToDouble(dataGrid1[i, 9].ToString())))
                                {
                                    int temp = Convert.ToInt32((Convert.ToDouble(dataGrid1[i, 8].ToString()) - Convert.ToDouble(dataGrid1[i, 9].ToString()))
                                          * Convert.ToDouble(dataGrid1[i, 13].ToString()));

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
                               + srno + "'");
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




                            string CombinePONo = "";
                            for (int i = 0; i < checkedListBox1.CheckedItems.Count; i++)
                                CombinePONo = CombinePONo + checkedListBox1.Items[i].ToString();

                            Database.GetExecuteNonQueryCommand("insert into DebitNote values('"
                               + DebitNoteNumber + "'," + DebitNotesrno + ",'Qty Difference','"
                               + srno + "','" + CombinePONo + "','" + comboPartyName.Text +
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
                               + "'," + textSpDutyAmount.Text + ",'" + CombinePONo
                               + "','" + "','" + textNote.Text
                               + "','" + textBatchNo.Text + "','','',''," + TotalDebitAmount
                               + ",'" + TotalAMountinwords + "','','')");


                            for (int i = 0; i < ArrItemCode.Count; i++)
                            {
                                if (dataGrid1[i, 0].ToString() == "True" && (Convert.ToDouble(dataGrid1[i, 8].ToString()) > Convert.ToDouble(dataGrid1[i, 9].ToString())))
                                {
                                    double DiscPer = 0;
                                    double ExcisePer = 0;
                                    double VatPer = 0;
                                    double TotalRates = 0;
                                    double DiscAmt = 0;
                                    ArrayList ArrDiscAmt = new ArrayList();
                                    for (int j = 0; j < ArrItemCode.Count; j++)
                                    {
                                        DiscAmt = 0;
                                        if (dataGrid1[j, 0].ToString() == "True")
                                        {
                                            Database.myreader = Database.GetExecuteReaderCommand("select Discount from Vw_PurchaseOrder where Purchasecode = '"
                                                  + dataGrid1[j, 15].ToString() + "' and Itemcode = '" + dataGrid1[j, 2].ToString() + "'");
                                            if (Database.myreader.Read())
                                                DiscPer = Convert.ToDouble(Database.myreader[0].ToString());
                                            Database.myreader.Close();

                                            if (DiscPer > 0)
                                                DiscAmt = ((Convert.ToDouble(dataGrid1[j, 13].ToString()) * DiscPer) / 100);
                                            TotalRates += (Convert.ToDouble(dataGrid1[j, 13].ToString()) - DiscAmt) * Convert.ToDouble(dataGrid1[j, 9].ToString());
                                        }
                                        ArrDiscAmt.Add(DiscAmt.ToString());

                                    }



                                    double TotalRate = Convert.ToDouble(ArrRate[i]);
                                    //DiscAmt = 0;
                                    double ExciseAmt = 0;
                                    double VatAmt = 0;

                                    TotalRate = (Convert.ToDouble(textBillAmount.Text)
                                                  * (Convert.ToDouble(dataGrid1[i, 13].ToString()) - Convert.ToDouble(ArrDiscAmt[i].ToString()))) / TotalRates;

                                    if (Convert.ToDouble(dataGrid1[i, 7]) < Convert.ToDouble(dataGrid1[i, 8]))
                                        dataGrid1[i, 6] = Convert.ToDouble(dataGrid1[i, 6]) - Convert.ToDouble(dataGrid1[i, 7]);
                                    else
                                        dataGrid1[i, 6] = Convert.ToDouble(dataGrid1[i, 6]) - Convert.ToDouble(dataGrid1[i, 8]);


                                    string ItemName = dataGrid1[i, 1].ToString();
                                    if (ItemName.Contains("'"))
                                        ItemName = ItemName.Replace("'", "''");

                                    Isavail = Database.GetExecuteNonQueryCommand("insert into debitnoteitem values('"
                                                                           + DebitNoteNumber + "'," + DebitNotesrno + ",'"
                                                                         + srno + "','" + dataGrid1[i, 15].ToString() + "','" + dateTimePicker1.Value.ToString("yyyy-MM-dd") + "','"
                                                                         + ItemName + "','" + dataGrid1[i, 2].ToString() + "',"
                                                                         + dataGrid1[i, 7].ToString() + "," + dataGrid1[i, 8].ToString()
                                                                         + ",'" + dataGrid1[i, 4].ToString() + "','" + comboReport.Text
                                                                         + "'," + dataGrid1[i, 5].ToString()
                                                                         + "," + dataGrid1[i, 6].ToString() + "," + StoreInwardsIndex
                                                                         + ",'" + dataGrid1[i, 14].ToString()
                                                                         + "'," + dataGrid1[i, 13].ToString() + "," + TotalRate
                                                                         + ",'" + FrmMain.UserName + "'," + dataGrid1[i, 8].ToString()
                                                                         + "," + DiscPer + "," + ExcisePer + ","
                                                                         + VatPer + "," + DiscAmt + "," + ExciseAmt + "," + VatAmt +
                                                                         ",'" + dataGrid1[i, 11].ToString() + "','"
                                                                         + dataGrid1[i, 10].ToString() + "'," + dataGrid1[i, 9].ToString()
                                                                         + ",'" + comboCompanyName.Text + "',0,0"
                                                                         + ",0," + (Convert.ToDouble(dataGrid1[i, 8].ToString()) - Convert.ToDouble(dataGrid1[i, 9].ToString()))
                                                                         + "," + (Convert.ToDouble(dataGrid1[i, 8].ToString()) - Convert.ToDouble(dataGrid1[i, 9].ToString())) *
                                                                         Convert.ToDouble(dataGrid1[i, 13].ToString()) + ")");
                                }
                            }
                            Database.CommitTransaction();
                        }
                    }
                }
                else
                {
                    for (int i = 0; i < TotalItemCount; i++)
                    {
                        if (dataGrid1[i, 0].ToString() == "True")
                        {
                            totalBasic += Convert.ToDouble(dataGrid1[i, 13].ToString());
                            if (Convert.ToDouble(dataGrid1[i, 8].ToString()) > Convert.ToDouble(dataGrid1[i, 9].ToString()))
                                IsApplicableDebitNote = true;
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
                            for (int i = 0; i < TotalItemCount; i++)
                            {
                                if (dataGrid1[i, 0].ToString() == "True" && (Convert.ToDouble(dataGrid1[i, 8].ToString()) > Convert.ToDouble(dataGrid1[i, 9].ToString())))
                                {
                                    int temp = Convert.ToInt32((Convert.ToDouble(dataGrid1[i, 8].ToString()) - Convert.ToDouble(dataGrid1[i, 9].ToString()))
                                          * Convert.ToDouble(dataGrid1[i, 13].ToString()));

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


                            string CombinePONo = "";
                            for (int i = 0; i < checkedListBox1.CheckedItems.Count; i++)
                                CombinePONo = CombinePONo + checkedListBox1.Items[i].ToString();

                            Database.GetExecuteNonQueryCommand("insert into DebitNote values('"
                               + DebitNoteNumber + "'," + DebitNotesrno + ",'Qty Difference','"
                               + srno + "','" + CombinePONo + "','" + comboPartyName.Text +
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
                               + "'," + textSpDutyAmount.Text + ",'" + CombinePONo
                               + "','" + "','" + textNote.Text
                               + "','" + textBatchNo.Text + "','','',''," + TotalDebitAmount
                               + ",'" + TotalAMountinwords + "')");


                            for (int i = 0; i < TotalItemCount; i++)
                            {
                                if (dataGrid1[i, 0].ToString() == "True" && (Convert.ToDouble(dataGrid1[i, 8].ToString()) > Convert.ToDouble(dataGrid1[i, 9].ToString())))
                                {


                                    double DiscPer = 0;
                                    double ExcisePer = 0;
                                    double VatPer = 0;
                                    double TotalRates = 0;
                                    double DiscAmt = 0;

                                    ArrayList ArrDiscAmt = new ArrayList();
                                    for (int j = 0; j < TotalItemCount; j++)
                                    {
                                        DiscAmt = 0;
                                        if (dataGrid1[j, 0].ToString() == "True")
                                        {
                                            Database.myreader = Database.GetExecuteReaderCommand("select Discount from Vw_PurchaseOrder where Purchasecode = '"
                                                  + dataGrid1[j, 15].ToString() + "' and Itemcode = '" + dataGrid1[j, 2].ToString() + "'");
                                            if (Database.myreader.Read())
                                                DiscPer = Convert.ToDouble(Database.myreader[0].ToString());
                                            Database.myreader.Close();

                                            if (DiscPer > 0)
                                                DiscAmt = ((Convert.ToDouble(dataGrid1[j, 13].ToString()) * DiscPer) / 100);
                                            TotalRates += (Convert.ToDouble(dataGrid1[j, 13].ToString()) - DiscAmt) * Convert.ToDouble(dataGrid1[j, 9].ToString());
                                        }
                                        ArrDiscAmt.Add(DiscAmt.ToString());
                                    }

                                    double TotalRate = Convert.ToDouble(ArrRate[i]);
                                    //DiscAmt = 0;
                                    double ExciseAmt = 0;
                                    double VatAmt = 0;

                                    TotalRate = (Convert.ToDouble(textBillAmount.Text)
                                                  * (Convert.ToDouble(dataGrid1[i, 13].ToString()) - Convert.ToDouble(ArrDiscAmt[i].ToString()))) / TotalRates;

                                    if (Convert.ToDouble(dataGrid1[i, 7]) < Convert.ToDouble(dataGrid1[i, 8]))
                                        dataGrid1[i, 6] = Convert.ToDouble(dataGrid1[i, 6]) - Convert.ToDouble(dataGrid1[i, 7]);
                                    else
                                        dataGrid1[i, 6] = Convert.ToDouble(dataGrid1[i, 6]) - Convert.ToDouble(dataGrid1[i, 8]);


                                    string ItemName = dataGrid1[i, 1].ToString();
                                    if (ItemName.Contains("'"))
                                        ItemName = ItemName.Replace("'", "''");


                                    Isavail = Database.GetExecuteNonQueryCommand("insert into debitnoteitem values('"
                                        + DebitNoteNumber + "'," + DebitNotesrno + ",'"
                                      + srno + "','" + dataGrid1[i, 15].ToString() + "','" + dateTimePicker1.Value.ToString("yyyy-MM-dd") + "','"
                                      + ItemName + "','" + dataGrid1[i, 2].ToString() + "',"
                                      + dataGrid1[i, 7].ToString() + "," + dataGrid1[i, 8].ToString()
                                      + ",'" + dataGrid1[i, 4].ToString() + "','" + comboReport.Text
                                      + "'," + dataGrid1[i, 5].ToString()
                                      + "," + dataGrid1[i, 6].ToString() + "," + StoreInwardsIndex
                                      + ",'" + dataGrid1[i, 14].ToString()
                                      + "'," + dataGrid1[i, 13].ToString() + "," + TotalRate
                                      + ",'" + FrmMain.UserName + "'," + dataGrid1[i, 8].ToString()
                                      + "," + DiscPer + "," + ExcisePer + ","
                                      + VatPer + "," + DiscAmt + "," + ExciseAmt + "," + VatAmt +
                                      ",'" + dataGrid1[i, 11].ToString() + "','"
                                      + dataGrid1[i, 10].ToString() + "'," + dataGrid1[i, 9].ToString()
                                      + ",'" + comboCompanyName.Text + "',0,0"
                                      + ",0," + (Convert.ToDouble(dataGrid1[i, 8].ToString()) - Convert.ToDouble(dataGrid1[i, 9].ToString()))
                                      + "," + (Convert.ToDouble(dataGrid1[i, 8].ToString()) - Convert.ToDouble(dataGrid1[i, 9].ToString())) *
                                      Convert.ToDouble(dataGrid1[i, 13].ToString()) + ")");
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

        private void frmStoreInwardsMultiPO_Load(object sender, EventArgs e)
        {
            Tools.CallFunction.Form_Load(Form_Load, this.Name);

        }




        private void ReadData(bool IsCondition)
        {
            try
            {
                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {

                    string condition = " and billamount = 0";

                    //Database.myreader = Database.GetExecuteReaderCommand("select * from mrnmodificationrequest where Storeinwardno = '"
                    //              + textStoreInwards.Text + "' and status = 'Approved' ");
                    //while (Database.myreader.Read())
                    //    condition = "";
                    //Database.myreader.Close();

                    if (0 != (int)Database.GetExecuteScalarCommand_return("select COUNT(*) from mrnmodificationrequest where Storeinwardno = '"
                                  + textStoreInwards.Text + "' and status = 'Approved' "))
                        condition = "";

                    if (textStoreInwards.Text == (string)Database.GetExecuteScalarCommand_return("SELECT TOP 1 SrNo FROM Vw_StoreInwards ORDER BY SysDate DESC"))
                        condition = "";


                    if (IsCondition)
                        condition = "";

                    DateTime date2 = Utility.nullDate;
                    string Compname = "";
                    string PartyName = "";
                    string PONo = "";
                    string Reportname = "";
                    string BLdate = "";

                    //DateTime Sydate = dateTimePicker1.Value;
                    Database.myreader = Database.GetExecuteReaderCommand("select CompanyName, PartyName from Vw_StoreInwards  where SrNo = '"
                              + textStoreInwards.Text + "' and BillofLadingNumber = '' and PONo != 'No PO'" + condition);
                    while (Database.myreader.Read())
                    {
                        Compname = Database.myreader["CompanyName"].ToString();
                        PartyName = Database.myreader["PartyName"].ToString();
                    }
                    Database.myreader.Close();

                    comboCompanyName.Text = Compname;
                    ApplySavedMRNGodown(textStoreInwards.Text); // MRN-GODOWN
                    if (!comboPartyName.Items.Contains(PartyName))
                        comboPartyName.Items.Add(PartyName);

                    comboPartyName.Text = PartyName;


                    ArrItemCode.Clear();
                    ArrRate.Clear();
                    dt.Rows.Clear();
                    DataRow dr;
                    TotalItemCount = 0;

                    checkedListBox1.Items.Clear();


                    if (condition == "")
                    {
                        DtChallanQty.ReadOnly = false;
                        DtRecdQty.ReadOnly = false;
                        DtAccptedQty.ReadOnly = false;
                    }
                    else
                    {
                        DtChallanQty.ReadOnly = true;
                        DtRecdQty.ReadOnly = true;
                        DtAccptedQty.ReadOnly = true;
                    }

                    ArrInwardUniqueNo.Clear();


                    Database.OpenConnection(Utility.MaterialConnectionString);
                    Database.myreader = Database.GetExecuteReaderCommand("select Vw_StoreInwards.*,finalquotation.Rate 'PoRate' from Vw_StoreInwards inner join finalquotation on finalquotation.transid = Vw_StoreInwards.purchasetransid where SrNo = '"
                                  + textStoreInwards.Text + "'  and BillofLadingNumber = '' and PONo != 'No PO' " + condition);
                    if (Database.myreader.HasRows)
                    {
                        while (Database.myreader.Read())
                        {
                            //  IsUpdate = true;
                            btnUpdate.Enabled = true;
                            btnSave.Enabled = false;
                            btnDelete.Enabled = true;
                            bool IsAvail = false;

                            for (int i = 0; i < checkedListBox1.Items.Count; i++)
                            {
                                if (checkedListBox1.Items[i].ToString() == Database.myreader["PONo"].ToString())
                                    IsAvail = true;
                            }
                            if (!IsAvail)
                                checkedListBox1.Items.Add(Database.myreader["PONo"].ToString());

                            ArrItemCode.Add(Database.myreader["ItemCode"].ToString());
                            ArrInwardUniqueNo.Add(Database.myreader["transid"].ToString());

                            dr = dt.NewRow();
                            dr[0] = "True";
                            dr[2] = Database.myreader["ItemName"].ToString();
                            dr[1] = Database.myreader["ItemCode"].ToString();
                            dr[4] = Database.myreader["Unit"].ToString();
                            dr[3] = Database.myreader["OrderQty"].ToString();
                            dr[5] = Database.myreader["PendingQty"].ToString();
                            dr[6] = Database.myreader["ChallanQty"].ToString();
                            dr[7] = Database.myreader["RecdQty"].ToString();
                            dr[8] = Database.myreader["AcceptedQty"].ToString();
                            dr[9] = Database.myreader["Purpose"].ToString();
                            dr[10] = Database.myreader["Expr1"].ToString();
                            dr[12] = Database.myreader["PoRate"].ToString();
                            dr[13] = "";
                            dr[15] = Database.myreader["purchasetransid"].ToString();
                            dr[14] = Database.myreader["PONo"].ToString();
                            dr[16] = Database.myreader["advlicenseno"].ToString();
                            dr[17] = Database.myreader["QtyPcs"].ToString();

                            dr[18] = Database.myreader["CGSTPer"].ToString();
                            dr[19] = Database.myreader["CGSTAmount"].ToString();
                            dr[20] = Database.myreader["SGSTPer"].ToString();
                            dr[21] = Database.myreader["SGSTAMount"].ToString();
                            dr[22] = Database.myreader["IGSTPer"].ToString();
                            dr[23] = Database.myreader["IGSTAmount"].ToString();
                            dr[24] = Convert.ToDouble(Database.myreader["Netwt"]);
                            dr[25] = Convert.ToDouble(Database.myreader["HSNCODE"]);

                            date2 = (DateTime)Database.myreader["sysDate"];
                            //PartyName = Database.myreader["PartyName"].ToString();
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
                            // Compname = Database.myreader["CompanyName"].ToString();
                            dateTimeChallan.Text = Database.myreader["ChallanDate"].ToString();

                            Reportname = Database.myreader["ReportType"].ToString();

                            textFrieght.Text = Database.myreader["Frieght"].ToString();
                            textPkg.Text = Database.myreader["PkgFwd"].ToString();
                            textOtherCharge.Text = Database.myreader["OtherChg"].ToString();
                            textBillAmount.Text = Database.myreader["BillAmount"].ToString();

                            comboCompanyName.Enabled = false;
                            //comboTypeOfPO.Enabled = false;
                            PONo = Database.myreader["PONo"].ToString();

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

                            comboReportType.Text = Database.myreader["Expr2"].ToString();

                            textDiscAmt.Text = Database.myreader["InwardDiscAmt"].ToString();
                            textDisc1Amt.Text = Database.myreader["DiscAmt1"].ToString();

                            //textDiscAmt.Text = Database.myreader["DiscAmt"].ToString();
                            //textDisc1Amt.Text = Database.myreader["DiscAmt1"].ToString();
                            textInsuranceAmount.Text = Database.myreader["InsuranceAmt"].ToString();
                            textSpDutyName.Text = Database.myreader["SpDutyName"].ToString();
                            textSpDutyAmount.Text = Database.myreader["SpDutyAmt"].ToString();

                            textBatchNo.Text = Database.myreader["BatchNo"].ToString();
                            textNote.Text = Database.myreader["Note"].ToString();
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
                            textBillofLadingNumber.Text = Database.myreader["BillofLadingNumber"].ToString();
                            textBillofEntryNumber.Text = Database.myreader["BillofEntryNumber"].ToString();
                            textFOBValue.Text = Database.myreader["FOBValue"].ToString();
                            textCIFValue.Text = Database.myreader["CIFValue"].ToString();
                            textAdditionalDuty.Text = Database.myreader["AdditionalDuty"].ToString();
                            textServiceTax.Text = Database.myreader["ServiceTax"].ToString();
                            comboAdvanceLicense.Text = Database.myreader["advlicenseno"].ToString();
                            comboExpenseHead.Text = Database.myreader["ExpenseHead"].ToString();
                            BLdate = Database.myreader["BlDate"].ToString();
                            textRoundOff.Text = Database.myreader["RoundOff"].ToString();
                            comboPaymentTerms.Text = Database.myreader["Paymentterms"].ToString();
                            TxtEwayNo.Text = Convert.ToString(Database.myreader["EWayNo"]);
                            dtpEway.Value = Convert.ToDateTime(Database.myreader["EWayDt"]);
                            txtTDS.Text = Convert.ToString(Database.myreader["TDSAMT"]);
                            txt_G_Inw_No.Text = Convert.ToString(Database.myreader["GateInwardNo"]);
                            dtp_G_Inw_Date.Value = Convert.ToDateTime(Database.myreader["GateInwardDate"]);

                            dt.Rows.Add(dr);
                        }
                    }
                    else
                    {
                        Database.myreader.Close();
                        Utility.CheckStoreInwardNo("PO Without Indent", textStoreInwards.Text, condition);
                    }
                    Database.myreader.Close();

                    dateTimePicker1.Value = date2;

                    dataGrid1.DataMember = "myDT";
                    dataGrid1.DataSource = ds;
                    Database.Closeconnection();
                    dateBLDate.Text = BLdate;
                    comboReport.Text = Reportname;

                    string[] s = comboAdvanceLicense.Text.Split(',');
                    for (int i = 0; i < comboAdvanceLicense.Items.Count; i++)
                    {
                        foreach (string s1 in s)
                        {
                            if (comboAdvanceLicense.Items[i].ToString() == s1)
                            {
                                comboAdvanceLicense.SetItemChecked(i, true);
                                break;
                            }
                        }
                    }

                    for (int i = 0; i < checkedListBox1.Items.Count; i++)
                    {
                        checkedListBox1.SetItemChecked(i, true);

                    }


                    //////////////////////////////////
                    try
                    {
                        if (Database.OpenConnection(Utility.MaterialConnectionString))
                        {
                            if (btnUpdate.Enabled == true)
                            {
                                ArrRate.Clear();
                                Database.myreader = Database.GetExecuteReaderCommand("select * from Vw_StoreInwards where SrNo = '"
                                          + textStoreInwards.Text + "'");
                                while (Database.myreader.Read())
                                    ArrRate.Add(Database.myreader["Rate"].ToString());
                                Database.myreader.Close();
                                Database.Closeconnection();
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        ErrorMessageBox.Show(ex);
                    }

                    //////////////////////////////

                }
            }
            catch (Exception ex)
            {
                btnSave.Enabled = true;
                btnUpdate.Enabled = false;
                ErrorMessageBox.Show(ex);
            }
        }

        private void textStoreInwards_MouseDoubleClick_1(object sender, MouseEventArgs e)
        {
            ReadData(false);
        }

        private void btnUpdate_Click_1(object sender, EventArgs e)
        {
            ArmRollPass("update");
            if (!mmCommonFunction.IsMSMEValidate(comboPartyName.Text))
            {
                MessageBox.Show("Please Update MSME Option in Vendor Master");
                return;
            }
            #region Check with Already Accounting Entry done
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
            #region Check for Approval Of PO 13.06.2020
            for (int i = 0; i < checkedListBox1.CheckedItems.Count; i++)
            {
                string pono = checkedListBox1.CheckedItems[i].ToString();
                int rec = Convert.ToInt32(Database.GetExecuteNonQueryCommand_retrun("Select count(*) from PurchasePayment where PoSignal='#' and PurchaseCode='" + pono + "'"));
                if (rec > 0)
                {
                    MessageBox.Show("PO : " + pono + " is not approved");
                    return;
                }
            }
            #endregion
            #region Check for HSnCode
            for (int i = 0; i < TotalItemCount; i++)
            {
                if (dataGrid1[i, 0].ToString() == "True")
                {

                    #region check with HSN and Netwt 27.09.2021
                    using (System.Data.SqlClient.SqlConnection con = new System.Data.SqlClient.SqlConnection(Utility.MaterialConnectionString))
                    {
                        con.Open();
                        string str = "select isNull(hsncode,''),deptt from item where itemcode = '" +
                       dataGrid1[i, 2].ToString() + "' and companyname ='" + comboCompanyName.Text + "'";

                        System.Data.SqlClient.SqlCommand command = new System.Data.SqlClient.SqlCommand(str, con);
                        System.Data.SqlClient.SqlDataReader reader = command.ExecuteReader();
                        if (reader.Read())
                        {
                            string st = Convert.ToString(reader[0]);
                            double Netwt = Utility.SafeConvertToDouble(dataGrid1[i, 25]);

                            if (st.Length == 0)
                            {
                                MessageBox.Show("Please mention HSN Code in Item :-" + dataGrid1[i, 1].ToString());
                                return;
                            }
                            if (st != dataGrid1[i, 26].ToString())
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
                    //    dataGrid1[i, 2].ToString() + "' and companyname ='" + comboCompanyName.Text + "'"));
                    //if (st.Length == 0)
                    //{
                    //    MessageBox.Show("Please mention HSN Code in Item :-" + dataGrid1[i, 1].ToString());
                    //    return;
                    //}
                    //else
                    //{
                    //    if (st != dataGrid1[i, 26].ToString())
                    //    {
                    //        ds.Tables["myDT"].Rows[i]["hsncode"] = st;
                    //    }
                    //}
                }
            }
            #endregion
            #region Bill date lock as per Voucher Type Lock In Accounts. 14.09.2020 Remove check as required to allow entry in Bill Date
            //if (!Utility.CheckAccountVoucherDateFreeze(dateTimeBill.Value, comboCompanyName.Text, "Purchase"))
            //{
            //    MessageBox.Show("This Bill date freezed");
            //    dateTimeBill.Focus();
            //    return;
            //}
            #endregion
            bool isAllow = false;

            int VenCnt = mmCommonFunction.VendorLedgerName(comboPartyName.Text, comboCompanyName.Text, dateTimePicker1.Value);
            if (VenCnt == 0)
            {
                MessageBox.Show("No Account Ledger Found for this Vendor.\nPlease Ask Account Dept to create Ledger for this Vendor");
                return;
            }

            diff();

            if (textBillAmount.Text != "0")
            {
                if (!IsDiff)
                    MessageBox.Show("Negative Differance Amount Is not allowed.");
                else
                    isAllow = true;

                if (TxtEwayNo.Text.Length == 0 && Utility.SafeConvertToDouble(textBillAmount.Text) >= 50000 && dateTimePicker1.Value >= Convert.ToDateTime("2018-02-01 00:00:00"))
                {
                    MessageBox.Show("Please Enter E-Way No");
                    return;
                }

            }

            else if (textBillAmount.Text == "0")
            {
                isAllow = true;
            }


            if (isAllow)
            {

                DateTime Billdate = new DateTime();
                DateTime challandate = new DateTime();
                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    Database.myreader = Database.GetExecuteReaderCommand("select billdate, challandate from storeinwardspayment where srno = '"
                    + textStoreInwards.Text + "'");
                    if (Database.myreader.Read())
                    {
                        Billdate = (DateTime)Database.myreader[0];
                        challandate = (DateTime)Database.myreader[1];
                    }
                    Database.myreader.Close();
                }
                #region 14.09.2020 Remove check as required to allow entry in Bill Date
                //if (dateTimeBill.Value >= dateTimePicker1.Value.AddDays(30) || dateTimeBill.Value <= dateTimePicker1.Value.AddDays(-30) && dateTimeBill.Value != Billdate)
                //{
                //    MessageBox.Show("Pl fill proper bill date");
                //}
                #endregion
                //if (dateTimeChallan.Value >= dateTimePicker1.Value.AddDays(30) || dateTimeChallan.Value <= dateTimePicker1.Value.AddDays(-30) && dateTimeChallan.Value != challandate)
                //{
                //    MessageBox.Show("Pl fill proper Challan date");
                //}
                if (textSpDutyName.Text == "" && Convert.ToDouble(textSpDutyAmount.Text) > 0)
                {
                    MessageBox.Show("Pl enter spceial duty name");
                }
                else if (IsNumeric(textRoundOff.Text) == false)
                    MessageBox.Show("Please enter  proper Round Off value");
                else
                {
                    bool isoverqty = false;
                    bool IsAvail = false;
                    if (Database.OpenConnection(Utility.MaterialConnectionString))
                    {
                        Database.myreader = Database.GetExecuteReaderCommand("select * from storeinwardspayment where partyname = '"
                            + comboPartyName.Text + "' and dbo.ufn_TrimLeadingCharacters(dbo.ufn_TrimTrailingCharacters(Rtrim(Ltrim(billno)),'.'),'0') = '" + textBillNo.Text + "' and yr = '"
                            + comboYear.Text + "' and cancel = '' and srno != '" + textStoreInwards.Text + "' ");
                        if (Database.myreader.Read())
                        {
                            MessageBox.Show("Bill No is already inwarded,Please mention another BillNo");
                            IsAvail = true;
                        }
                        Database.myreader.Close();

                        if (!IsAvail)
                        {
                            //Database.myreader = Database.GetExecuteReaderCommand("select * from storeinwardspayment where partyname = '"
                            //    + comboPartyName.Text + "' and dbo.ufn_TrimLeadingCharacters(dbo.ufn_TrimTrailingCharacters(Rtrim(Ltrim(challanno)),'.'),'0') = '" + textChallanNo.Text + "' and yr = '"
                            //    + comboYear.Text + "' and cancel = '' and srno != '" + textStoreInwards.Text + "'");

                            Database.myreader = Database.GetExecuteReaderCommand("select * from storeinwardspayment with(nolock) where partyname = '"
                                + comboPartyName.Text + "' and  (dbo.ufn_TrimLeadingCharacters(dbo.ufn_TrimTrailingCharacters(Rtrim(Ltrim(challanno)),'.'),'0')= '" + textChallanNo.Text + "' and len(challanno)>0) and yr = '"
                                + comboYear.Text + "' and cancel = '' and ChallanDate='" + dateTimeChallan.Value.ToString("yyyy-MM-dd") + "' and " +
                                " CompanyName='" + comboCompanyName.Text + "' and srno != '" + textStoreInwards.Text + "'");

                            if (Database.myreader.Read())
                            {
                                MessageBox.Show("Challan No is already inwarded,Please mention another ChallanNo");
                                //IsAvail = true;
                            }
                            Database.myreader.Close();
                        }
                        Database.Closeconnection();
                    }
                    if (!IsAvail)
                    {
                        if (comboDeptt.Text == "")
                            MessageBox.Show("Please Enter Deptt Name");
                        if (comboMRNGodown == null || comboMRNGodown.Text.Trim().Length == 0)
                        {
                            MessageBox.Show("Please select godown"); // MRN-GODOWN
                            return;
                        }
                        string BLDate = "";
                        if (dateBLDate.Checked)
                            BLDate = dateBLDate.Value.ToString(mmCommonFunction.ERPDBDateSettings());
                        else
                            BLDate = "";
                        try
                        {
                            for (int i = 0; i < ArrItemCode.Count; i++)
                            {
                                if (!isoverqty)
                                {

                                    double DiffrenceChallanQty = 0;
                                    double DiffrenceRecdQty = 0;
                                    double DifferenceAcceptedQty = 0;
                                    if (Database.OpenConnection(Utility.MaterialConnectionString))
                                    {
                                        Database.myreader = Database.GetExecuteReaderCommand("select ChallanQty,RecdQty,AcceptedQty from StoreInwards where Itemcode = '"
                                            + ArrItemCode[i].ToString() + "' and srno = '" + textStoreInwards.Text + "' and purchasetransid=" + dataGrid1[i, 16].ToString() + "");
                                        if (Database.myreader.Read())
                                        {
                                            DiffrenceChallanQty = Convert.ToDouble(dataGrid1[i, 7]) - Convert.ToDouble(Database.myreader["ChallanQty"].ToString());
                                            DiffrenceRecdQty = Convert.ToDouble(dataGrid1[i, 8]) - Convert.ToDouble(Database.myreader["RecdQty"].ToString());
                                            DifferenceAcceptedQty = Convert.ToDouble(dataGrid1[i, 9]) - Convert.ToDouble(Database.myreader["AcceptedQty"].ToString());
                                        }
                                        Database.myreader.Close();

                                        dataGrid1[i, 6] = Convert.ToDouble(dataGrid1[i, 6]) - DifferenceAcceptedQty;
                                        #region Check with Item's Tolerance variable for Tolerance limit check by raj 17-12-2019
                                        double dblTolerance = mmCommonFunction.ItemTolerance(dataGrid1[i, 2].ToString(), comboCompanyName.Text);
                                        if (((Convert.ToDouble(dataGrid1[i, 6]) + Convert.ToDouble(dataGrid1[i, 9])) + (Convert.ToDouble(dataGrid1[i, 5]) * dblTolerance))
                                            < Convert.ToDouble(dataGrid1[i, 9]))
                                        {
                                            isoverqty = true;
                                        }
                                        #endregion

                                        //if (((Convert.ToDouble(dataGrid1[i, 6]) + Convert.ToDouble(dataGrid1[i, 9])) + (Convert.ToDouble(dataGrid1[i, 5]) * .1)) < Convert.ToDouble(dataGrid1[i, 9]))
                                        //    isoverqty = true;
                                        if (isoverqty)
                                        {
                                            MessageBox.Show("Accepted Qty is more than Pending Qty");
                                        }

                                        else
                                        {
                                            Database.BeginTransaction();
                                            //StockInHand = GetStock_Item(dataGrid1[i, 2].ToString());
                                            //StockInHand = StockInHand + DifferenceAcceptedQty;
                                            PostMRNQty(dataGrid1[i, 2].ToString(), DifferenceAcceptedQty, dataGrid1[i, 12].ToString(), LineGodownAt(i));

                                            string PurchaseCodeNo = "";
                                            //Update value in Purchase Order
                                            for (int k = 0; k < checkedListBox1.Items.Count; k++)
                                            {
                                                PurchaseCodeNo = "";
                                                Database.myreader = Database.GetExecuteReaderCommand("select Purchasecode from Vw_PurchaseOrder where  Itemcode = '"
                                                                                    + dataGrid1[i, 2].ToString() + "' and purchasecode = '"
                                                                                    + checkedListBox1.Items[k].ToString()
                                                                                    + "'  and transid=" + dataGrid1[i, 16].ToString() + " ");
                                                if (Database.myreader.Read())
                                                    PurchaseCodeNo = Database.myreader[0].ToString();
                                                Database.myreader.Close();
                                                UpdatePendingQty_FinalQuotation_Itemcode(PurchaseCodeNo, Convert.ToDouble(dataGrid1[i, 6]), dataGrid1[i, 2].ToString(), Convert.ToInt32(dataGrid1[i, 16].ToString()));
                                                if (PurchaseCodeNo != "")
                                                {
                                                    //  UpdatePendingQty_FinalQuotation_Itemcode(PurchaseCodeNo, Convert.ToDouble(dataGrid1[i, 6]), ArrItemCode[i].ToString());
                                                    break;
                                                }
                                            }

                                            double DiscPer = 0;
                                            double TotalRates = 0;
                                            double DiscAmt = 0;

                                            ArrayList ArrDisAMt = new ArrayList();
                                            for (int j = 0; j < ArrItemCode.Count; j++)
                                            {
                                                DiscAmt = 0;
                                                if (dataGrid1[j, 0].ToString() == "True")
                                                {
                                                    DiscPer = 0;
                                                    Database.myreader = Database.GetExecuteReaderCommand("select Discount from Vw_PurchaseOrder where Purchasecode = '"
                                                        + dataGrid1[j, 15].ToString() + "' and Itemcode = '" + dataGrid1[j, 2].ToString() + "'and transid=" + dataGrid1[i, 16].ToString() + "");
                                                    if (Database.myreader.Read())
                                                        DiscPer = Math.Round(Convert.ToDouble(Database.myreader[0].ToString()), 6);
                                                    Database.myreader.Close();

                                                    DiscAmt = 0;
                                                    if (DiscPer > 0)
                                                        DiscAmt = Math.Round(((Convert.ToDouble(ArrRate[j]) * DiscPer) / 100), 4);
                                                    //TotalRates += (Convert.ToDouble(ArrRate[j]) - DiscAmt) * Convert.ToDouble(dataGrid1[j, 9].ToString());

                                                    double total = (Convert.ToDouble(ArrRate[j]) - DiscAmt) * Convert.ToDouble(dataGrid1[j, 9].ToString());
                                                    TotalRates += total + Convert.ToDouble(dataGrid1[j, 20].ToString())
                                                         + Convert.ToDouble(dataGrid1[j, 22].ToString()) + Convert.ToDouble(dataGrid1[j, 24].ToString());
                                                }
                                                ArrDisAMt.Add(DiscAmt.ToString());
                                            }

                                            DiscPer = 0;
                                            DiscAmt = 0;

                                            Database.myreader = Database.GetExecuteReaderCommand("select Discount from Vw_PurchaseOrder where Purchasecode = '"
                                                           + PurchaseCodeNo + "' and Itemcode = '" + dataGrid1[i, 2].ToString() + "' and transid=" + dataGrid1[i, 16].ToString() + "");
                                            while (Database.myreader.Read())
                                                DiscPer = Math.Round(Convert.ToDouble(Database.myreader[0].ToString()), 6);
                                            Database.myreader.Close();


                                            if (DiscPer > 0)
                                                DiscAmt = Math.Round(((Convert.ToDouble(dataGrid1[i, 13].ToString()) * DiscPer) / 100), 4);


                                            int StoreinwardsIndex = 0;
                                            Database.myreader = Database.GetExecuteReaderCommand("select SIIndex from storeinwards where srno = '"
                                                           + textStoreInwards.Text + "'");
                                            while (Database.myreader.Read())
                                                StoreinwardsIndex = Convert.ToInt32(Database.myreader[0].ToString());
                                            Database.myreader.Close();


                                            double TotalRate = Convert.ToDouble(ArrRate[i]);
                                            double ExciseAmt = 0;
                                            // double VatAmt = 0;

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

                                            if (TotalRates > 0)
                                                TotalRate = (BillAmount * (Convert.ToDouble(ArrRate[i].ToString()) - Convert.ToDouble(ArrDisAMt[i].ToString()))) / TotalRates;

                                            if (Database.GetExecuteNonQueryCommand("update StoreInwards set  Unit = '" + dataGrid1[i, 4].ToString()
                                                        + "',OrderQty = " + GridNum(i, 5)
                                                        + ",PendingQty = " + GridNum(i, 6)
                                                        + ",ChallanQty = " + GridNum(i, 7)
                                                        + ",RecdQty = " + GridNum(i, 8)
                                                        + ",AcceptedQty = " + GridNum(i, 9)
                                                        + ",Purpose ='" + dataGrid1[i, 10].ToString()
                                                        + "',Remarks = '" + dataGrid1[i, 11].ToString()
                                                        + "',ExciseAmt = " + ExciseAmt.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                                        + ",amount = " + TotalRate.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                                        + ",Rate = " + GridNum(i, 13)
                                                        + ",Qtypcs = " + GridNum(i, 18)
                                                        + ",Advlicenseno = '" + dataGrid1[i, 17].ToString()
                                                        + "',CGSTPer = " + GridNum(i, 19)
                                                        + ",CGSTAmount = " + GridNum(i, 20)
                                                        + ",SGSTPer = " + GridNum(i, 21)
                                                        + ",SGSTAmount = " + GridNum(i, 22)
                                                        + ",IGSTPer = " + GridNum(i, 23)
                                                        + ",IGSTAmount = " + GridNum(i, 24)
                                                        + ",Netwt = " + GridNum(i, 25)
                                                        + ",HSNCODE = " + Utility.SafeConvertToDouble(dataGrid1[i, 26].ToString())
                                                        + " where Itemcode = '" + ArrItemCode[i].ToString() + "' and srno = '" +
                                                        textStoreInwards.Text + "' and transid = '" + ArrInwardUniqueNo[i].ToString()
                                                        + "'"))
                                            {
                                                if (i == ArrItemCode.Count - 1)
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
                                                    if (Database.GetExecuteNonQueryCommand("update StoreInwardsPayment set DorOfBill = '" + textDorOfBill.Text
                                                                                       + "',VehicalNo = '" + textVehicalNo.Text
                                                                                       + "',BillNo = '" + textBillNo.Text
                                                                                       + "',TransportName = '" + comboTransportName.Text
                                                                                       + "',LRNoDate = '" + textLRNoDate.Text
                                                                                       + "',ChallanNo = '" + textChallanNo.Text
                                                                                       + "',MRNO = '" + textMRNo.Text
                                                                                       + "',Other = '" + textOther.Text
                                                                                       + "',Remarks = '" + textRemarks.Text
                                                                                       + "',ChallanDate = '" + dateTimeChallan.Value.ToString(Tools.ToolsCommonFunction.ERPDBDateSettings())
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
                                                                                       + "',BillDate = '" + dateTimeBill.Value.ToString(Tools.ToolsCommonFunction.ERPDBDateSettings())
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
                                                                                       + "',ExpenseHead = '"
                                                                                       + comboExpenseHead.Text + "',Paymentterms = '"
                                                                                       + comboPaymentTerms.Text + "',BLDate = '" + BLDate
                                                                                       + "',RoundOff=" + textRoundOff.Text + ",Gate_Inward_No='" + txt_G_Inw_No.Text
                                                                                       + "',Gate_Inward_Date='" + dtp_G_Inw_Date.Value.ToString("yyyy-MM-dd") + "',"
                                                                                       + " EWayNo='" + TxtEwayNo.Text + "',EWayDt='" + dtpEway.Value.ToString("yyyy-MM-dd") + "',"
                                                                                       + " TDSAmt=" + Utility.SafeConvertToDouble(txtTDS.Text) + " where Srno = '" + textStoreInwards.Text + "'"))
                                                    {
                                                        Database.GetExecuteNonQueryCommand("update storeinwardspayment set BLDate = Null where srno = '"
                                                       + textStoreInwards.Text + "' and BLdate = '01/01/1900' ");
                                                        MessageBox.Show("StoreInwards " + textStoreInwards.Text + " is successfully updated");
                                                    }
                                                }

                                            }
                                            Database.CommitTransaction();
                                            //DebitNote(textStoreInwards.Text, StoreinwardsIndex);

                                            Database.Closeconnection();

                                            Utility.UserInformation("Update ", "Inwards No is Updated for this Inwards " + textStoreInwards.Text
                                            + "against purchase order " + PurchaseCodeNo);
                                        }
                                    }
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            Database.RollBackTransaction();
                            ErrorMessageBox.Show(ex);
                        }
                    }
                }
            }
        }

        private void toolStripButton1_Click_1(object sender, EventArgs e)
        {
            TabClass.OpenForm(new frmPrintStoreInwards(textStoreInwards.Text));
        }

        private void toolStripButton2_Click_1(object sender, EventArgs e)
        {
            TabClass.OpenForm(new frmPrintMRN(textMRNo.Text));
        }

        private void btnDelete_Click(object sender, EventArgs e)
        {
            ArmRollPass("delete");
            //try
            //{
            //    for (int i = 0; i < ArrItemCode.Count; i++)
            //    {
            //        double StockInHand = 0;
            //        double DiffrenceChallanQty = 0;
            //        double DiffrenceRecdQty = 0;
            //        double DiffAcceptedQty = 0;
            //        if (Database.OpenConnection(Utility.MaterialConnectionString))
            //        {
            //            Database.myreader = Database.GetExecuteReaderCommand("select * from StoreInwards where Itemcode = '"
            //                + ArrItemCode[i].ToString() + "' and srno = '" + textStoreInwards.Text + "'");
            //            if (Database.myreader.Read())
            //            {
            //                DiffrenceChallanQty = 0 - Convert.ToDouble(Database.myreader["ChallanQty"].ToString());
            //                DiffrenceRecdQty = 0 - Convert.ToDouble(Database.myreader["RecdQty"].ToString());
            //                DiffAcceptedQty = 0 - Convert.ToDouble(Database.myreader["AcceptedQty"].ToString());
            //            }
            //            Database.myreader.Close();

            //            dataGrid1[i, 6] = Convert.ToDouble(dataGrid1[i, 6]) - DiffAcceptedQty;

            //            //StockInHand = GetStock_Item(dataGrid1[i, 2].ToString());
            //            //StockInHand = StockInHand + DiffAcceptedQty;
            //            PostMRNQty(dataGrid1[i, 2].ToString(), DiffAcceptedQty, dataGrid1[i, 12].ToString(), LineGodownAt(i));
            //            //Update value in Purchase Order

            //            string PurchaseCodeNo = "";
            //            //Update value in Purchase Order
            //            for (int k = 0; k < checkedListBox1.Items.Count; k++)
            //            {
            //                PurchaseCodeNo = "";
            //                Database.myreader = Database.GetExecuteReaderCommand("select Purchasecode from Vw_PurchaseOrder where  Itemcode = '"
            //                                                    + dataGrid1[i, 2].ToString() + "' and purchasecode = '"
            //                                                    + checkedListBox1.Items[k].ToString()
            //                                                    + "'");
            //                if (Database.myreader.Read())
            //                    PurchaseCodeNo = Database.myreader[0].ToString();
            //                Database.myreader.Close();

            //                if (PurchaseCodeNo != "")
            //                {
            //                    UpdatePendingQty_FinalQuotation_Itemcode(PurchaseCodeNo, Convert.ToDouble(dataGrid1[i, 6]), ArrItemCode[i].ToString());
            //                    break;
            //                }
            //            }

            //            UpdatePendingQty_FinalQuotation_Itemcode(PurchaseCodeNo, Convert.ToDouble(dataGrid1[i, 6]), ArrItemCode[i].ToString());

            //        }
            //    }

            //    if (Database.OpenConnection(Utility.MaterialConnectionString))
            //    {
            //        Database.GetExecuteNonQueryCommand("delete from storeinwards where srno = '" + textStoreInwards.Text + "'");
            //        if (Database.GetExecuteNonQueryCommand("delete from storeinwardspayment where srno = '" + textStoreInwards.Text + "'"))
            //            MessageBox.Show("Inwards No " + textStoreInwards.Text + " is deleted successfully");
            //        Database.Closeconnection();
            //    }
            //    Utility.UserInformation("Delete", "Inwards No " + textStoreInwards.Text + " is deleted");
            //}
            //catch (Exception ex)
            //{
            //    ErrorMessageBox.Show(ex);
            //}
        }
        private void btnInit_Click_new(object sender, EventArgs e)
        {
            dt.Rows.Clear();
            textRemarks.Text = "";
            textInsuranceAmount.Text = "0";
            comboPaymentTerms.Text = "";
            textInwardHiEduAmt.Text = "0";
            textInwardHiEduPer.Text = "0";
            textInwardEduCessPer.Text = "0";
            textInwardEduCessAmt.Text = "0";
            textInwardExciseAmt.Text = "0";
            textInwardExcisePer.Text = "0";
            textInwardVatAmt.Text = "0";
            textInwardVatPer.Text = "0";
            textRoundOff.Text = "0";
            textInwardAddVatAmt.Text = "0";
            textInwardAddVatPer.Text = "0";
            textDiscAmt.Text = "0";
            textDisc1Amt.Text = "0";
            textBillAmount.Text = "0";
            textFrieght.Text = "0";
            textSpDutyName.Text = "";
            textSpDutyAmount.Text = "0";
            textNote.Text = "";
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
            textChallanNo.Text = "";
            textRemarks.Text = "";

            textVehicalNo.Text = "";

            comboTransportName.Text = "";
            comboExpenseHead.Text = "";

            IsPurchaseRegister = false;
            btnDelete.Enabled = false;
            btnUpdate.Enabled = false;
            btnSave.Enabled = true;
            DtChallanQty.ReadOnly = false;
            DtRecdQty.ReadOnly = false;
            DtAccptedQty.ReadOnly = false;

            txt_G_Inw_No.Text = "";
            dtp_G_Inw_Date.Value = DateTime.Today;
            TxtEwayNo.Text = "";
            dtpEway.Value = DateTime.Today;
            if (Database.OpenConnection(Utility.MaterialConnectionString))
            {
                comboPartyName.Items.Clear();
                Database.myreader = Database.GetExecuteReaderCommand("select firmname from Vendor where isnull(IsClosed,0)=0 order by firmname");
                while (Database.myreader.Read())
                    comboPartyName.Items.Add(Database.myreader[0].ToString());
                Database.myreader.Close();
                comboPartyName.Text = "";
            }
        }

        private void toolStripButton3_Click(object sender, EventArgs e)
        {
            TabClass.OpenForm(new frmPrintMRNwithPO());
        }

        private void comboItemName_SelectedIndexChanged(object sender, EventArgs e)
        {
            try
            {
                checkedListBox1.Items.Clear();
                dt.Rows.Clear();
                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    Database.myreader = Database.GetExecuteReaderCommand("select distinct(purchasecode) from  vw_purchaseorder where  Companyname = '"
                        + comboCompanyName.Text + "' and firmname = '" + comboPartyName.Text + "' and ItemDesc = '"
                        + comboItemName.Text + "' and purchasecode like '%"
                        + comboYear.Text + "%' order by purchasecode");
                    while (Database.myreader.Read())
                        checkedListBox1.Items.Add(Database.myreader["PurchaseCode"].ToString());
                    Database.myreader.Close();
                    Database.Closeconnection();
                }

            }
            catch (Exception ex)
            {
                ErrorMessageBox.Show(ex);
            }
        }

        private void toolStripButton4_Click(object sender, EventArgs e)
        {
            if (!FrmMain.IsCreateStoreinwards)
                MessageBox.Show("you have no right to access Store Inwards");
            else
            {
                TabClass.OpenForm(new frmStoreInwardsMultiPO());
            }
        }

        private void toolStripButton5_Click(object sender, EventArgs e)
        {
            if (!FrmMain.IsCreateStoreinwards)
                MessageBox.Show("you have no right to access Store Inwards");
            else
            {
                TabClass.OpenForm(new frmStoreInwardsWithoutPO());
            }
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
            if (comboCategory.Text == "SALES RETURN")
            {
                comboSubCategory.Items.Clear();
                comboSubCategory.Text = "";

                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    Database.myreader = Database.GetExecuteReaderCommand("select distinct(subcategory) from categorymaster where category = '" +
                        comboCategory.Text + "' order by subcategory");
                    while (Database.myreader.Read())
                        comboSubCategory.Items.Add(Database.myreader[0].ToString());
                    Database.myreader.Close();
                    Database.Closeconnection();
                }
                if (comboSubCategory.Items.Count > 0)
                    comboSubCategory.SelectedIndex = 0;
            }

        }

        private void comboSubCategory_SelectedIndexChanged(object sender, EventArgs e)
        {
            comboReportType.Items.Clear();
            comboReportType.Text = "";

            if (Database.OpenConnection(Utility.MaterialConnectionString))
            {
                Database.myreader = Database.GetExecuteReaderCommand("select Reporttype from Categorymaster where subcategory = '"
                + comboSubCategory.Text + "' and category = '" + comboCategory.Text + "' ");
                if (Database.myreader.Read())
                {
                    comboReportType.Items.Add(Database.myreader[0].ToString());
                }
                Database.myreader.Close();

            }
            if (comboReportType.Items.Count > 0)
                comboReportType.SelectedIndex = 0;
        }

        private void diff()
        {
            try
            {
                bool blnWaste = false;
                double diffamount = 0;
                double itemamount = 0;
                if (TotalItemCount == 0)
                    TotalItemCount = ArrItemCode.Count;
                IsDiff = false;
                IsAllCkeck = false;
                double itemValue = 0; //28.06.2021
                double TDSAmt = 0;//28.06.2021

                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    for (int i = 0; i < TotalItemCount; i++)
                    {
                        if (dataGrid1[i, 0].ToString() == "True")
                        {
                            // string PurchaseCodeNo = "";

                            double DiscPer = 0;

                            double TotalRates = 0;
                            double DiscAmt = 0;
                            ArrayList ArrDiscAmt = new ArrayList();
                            for (int j = 0; j < TotalItemCount; j++)
                            {
                                DiscAmt = 0;
                                if (dataGrid1[j, 0].ToString() == "True")
                                {
                                    //Database.myreader = Database.GetExecuteReaderCommand("select Purchasecode from Vw_PurchaseOrder where  Itemcode = '"
                                    //        + dataGrid1[j, 2].ToString() + "'");
                                    //if (Database.myreader.Read())
                                    //    PurchaseCodeNo = Database.myreader[0].ToString();
                                    //Database.myreader.Close();
                                    if (dataGrid1[j, 2].ToString().ToLower() == "WIP00031".ToLower() ||
                                        dataGrid1[j, 1].ToString().ToLower().Contains("wastage".ToLower()))
                                        blnWaste = true;

                                    Database.myreader = Database.GetExecuteReaderCommand("select Discount from Vw_PurchaseOrder where Purchasecode = '"
                                          + dataGrid1[j, 15].ToString() + "' and Itemcode = '" + dataGrid1[j, 2].ToString() + "' and transid=" + dataGrid1[j, 16].ToString() + "");
                                    if (Database.myreader.Read())
                                        DiscPer = Math.Round(Convert.ToDouble(Database.myreader[0].ToString()), 6);
                                    Database.myreader.Close();

                                    if (DiscPer > 0)
                                        DiscAmt = Math.Round(((Convert.ToDouble(ArrRate[j]) * DiscPer) / 100), 4);
                                    double total = (Convert.ToDouble(ArrRate[j]) - DiscAmt) * Convert.ToDouble(dataGrid1[j, 9]);
                                    TotalRates += total + Convert.ToDouble(dataGrid1[j, 20].ToString())
                                         + Convert.ToDouble(dataGrid1[j, 22].ToString()) + Convert.ToDouble(dataGrid1[j, 24].ToString());
                                }

                                ArrDiscAmt.Add(DiscAmt.ToString());

                            }


                            DiscPer = 0;
                            DiscAmt = 0;

                            Database.myreader = Database.GetExecuteReaderCommand("select Discount from Vw_PurchaseOrder where Purchasecode = '"
                                           + dataGrid1[i, 15].ToString()
                                           + "' and Itemcode = '" + dataGrid1[i, 2].ToString() + "' and transid=" + dataGrid1[i, 16].ToString() + "");
                            while (Database.myreader.Read())
                                DiscPer = Math.Round(Convert.ToDouble(Database.myreader[0].ToString()), 6);
                            Database.myreader.Close();

                            if (DiscPer > 0)
                                DiscAmt = Math.Round(((Convert.ToDouble(dataGrid1[i, 13].ToString()) * DiscPer) / 100), 4);



                            double TotalRate = Convert.ToDouble(ArrRate[i]);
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
                                          * (Convert.ToDouble(ArrRate[i].ToString()) - Convert.ToDouble(ArrDiscAmt[i].ToString()))) / TotalRates;

                            itemamount = itemamount + ((Convert.ToDouble(dataGrid1[i, 13]) - DiscAmt) * Convert.ToDouble(dataGrid1[i, 9]))
                                 + Convert.ToDouble(dataGrid1[i, 20]) + Convert.ToDouble(dataGrid1[i, 22]) + Convert.ToDouble(dataGrid1[i, 24]);

                            itemValue += ((Convert.ToDouble(dataGrid1[i, 13]) - DiscAmt) * Convert.ToDouble(dataGrid1[i, 9]));
                        }


                    }
                    if (textSpDutyName.Text.ToLower().Contains("tcs") || blnWaste)
                        TDSAmt = 0;
                    else
                        TDSAmt = mmCommonFunction.LoadTDSLedger(comboCompanyName.Text, comboPartyName.Text, itemValue, dateTimePicker1.Value);

                    txtTDS.Text = Math.Round(TDSAmt, FrmMain.ERPAmoutnDigit).ToString();
                    diffamount = Math.Round(Convert.ToDouble(textBillAmount.Text) - (Convert.ToDouble(textFrieght.Text) + Convert.ToDouble(textRoundOff.Text) + itemamount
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


                    MessageBox.Show("Differece Amount is :  " + diffamount);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString());
            }
        }
        private void BtnDiff_Click(object sender, EventArgs e)
        {
            try
            {
                diff();
            }
            catch (Exception ex)
            {
                ErrorMessageBox.Show(ex);
            }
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
                    if (dtOld.Date.DayOfWeek.ToString() != dt.Date.DayOfWeek.ToString())
                    {
                        PartynameChange();
                        dtOld = dateTimePicker1.Value;
                    }
                }
            }
            catch (Exception ex)
            {
                ErrorMessageBox.Show(ex);
            }
        }

        void PartynameChange()
        {
            try
            {
                if (comboPartyName.Text.Length == 0) return;
                textSupplierName.Text = comboPartyName.Text;
                checkedListBox1.Items.Clear();
                checkedListBox1.Text = "";
                dt.Rows.Clear();
                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    Database.myreader = Database.GetExecuteReaderCommand("select distinct(purchasecode) from  vw_purchaseorder where  Companyname = '"
                    + comboCompanyName.Text + "' and pendingqty > 0 and ( firmname = '"
                    + comboPartyName.Text + "' or firmname in (select vendorname from alternativevendormaster where alternativename = '"
                    + comboPartyName.Text + "' union  select alternativename from alternativevendormaster where vendorname = '"
                    + comboPartyName.Text + "') ) and sysdate <= '" + dateTimePicker1.Value.ToString("yyyy-MM-dd") + "' and storecode = '' and "
                    + " purchasecode not in (select pono from poclosing)  and (purchasecode in (select o.pono from approvepo o inner join POAllocation p "
                    + " on p.username=ApprovalName "
                    + " where p.authority=1  and status like '%approved%'  "
                    + " Union select distinct(purchasecode) from  vw_purchaseorder where  Companyname = '" + comboCompanyName.Text + "' and pendingqty > 0   "
                    + " and PoSignal='#' and firmname in ( select FirmName from InternalVendor v where v.FirmName = '"
                    + comboPartyName.Text + "' and actualCompanyId>0  ))) "
                    + "  order by purchasecode desc");
                    //+ "  )" //or firmname in (select firmname from InternalVendor) remove due to allow store person po approved from plant hod
                    while (Database.myreader.Read())
                        checkedListBox1.Items.Add(Database.myreader["Purchasecode"].ToString());
                    Database.myreader.Close();
                    Database.Closeconnection();

                    //  checkedListBox1.Items.Add("PIL/CAP/15-16/50");

                }
            }
            catch (Exception ex)
            {
                ErrorMessageBox.Show(ex);
            }
        }

        private void button3_Click_1(object sender, EventArgs e)
        {
            string pono = checkedListBox1.Items[checkedListBox1.SelectedIndex].ToString();
            TabClass.OpenForm(new frmPrintPurchaseOrder(pono));
        }

        private void dateBLDate_ValueChanged(object sender, EventArgs e)
        {
            try
            {
                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    double exrate = 1;
                    for (int i = 0; i < TotalItemCount; i++)
                    {
                        string currency = "";
                        double rate = 0;
                        if (dataGrid1[i, 15].ToString() != "")
                        {
                            Database.myreader = Database.GetExecuteReaderCommand("select * from purchasepayment where purchasecode = '"
                                + dataGrid1[i, 15].ToString() + "'");
                            if (Database.myreader.Read())
                            {
                                currency = Database.myreader["currency"].ToString();
                            }
                            Database.myreader.Close();

                            Database.myreader = Database.GetExecuteReaderCommand("select rate from finalquotation where purchasecode = '"
                                + dataGrid1[i, 15].ToString() + "' and transid = "
                                + dataGrid1[i, 16].ToString() + "");
                            if (Database.myreader.Read())
                            {
                                rate = Convert.ToDouble(Database.myreader["Rate"].ToString());
                            }
                            Database.myreader.Close();

                            if (chkExport.Checked)
                                Database.myreader = Database.GetExecuteReaderCommand("select Dollar,Pound,Euro,CHF from Despatch..currency where ('" + dateBLDate.Value.ToString("yyyy-MM-dd") + "'  between sysdate and todate ) or ('" + dateBLDate.Value.ToString("yyyy-MM-dd") + "' >= sysdate and todate is NULL) ");
                            else
                                Database.myreader = Database.GetExecuteReaderCommand("select Dollar,Pound,Euro,CHF from Despatch..currencyimport where ('" + dateBLDate.Value.ToString("yyyy-MM-dd") + "'  between sysdate and todate ) or ('" + dateBLDate.Value.ToString("yyyy-MM-dd") + "' >= sysdate and todate is NULL) ");

                            if (Database.myreader.Read())
                            {
                                if (currency == "EURO")
                                    exrate = Convert.ToDouble(Database.myreader[2].ToString());
                                else if (currency == "GBP")
                                    exrate = Convert.ToDouble(Database.myreader[1].ToString());
                                else if (currency == "USD")
                                    exrate = Convert.ToDouble(Database.myreader[0].ToString());
                                else
                                    exrate = 1;
                            }
                            Database.myreader.Close();

                            dataGrid1[i, 13] = Convert.ToString(exrate * rate);
                            ArrRate[i] = Convert.ToString(exrate * rate);

                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ErrorMessageBox.Show(ex);
            }

        }
        /// <summary>
        /// MM_SI : Store Inwards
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

        private void comboPartyName_Leave(object sender, EventArgs e)
        {
            PartynameChange();
        }

        private void comboPartyName_SelectedIndexChanged(object sender, EventArgs e)
        {
            try
            {
                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    lblgstin.Text = "";
                    string gstin = Convert.ToString(Database.GetExecuteNonQueryCommand_retrun("Select NewGSTNo from vendor where firmname='" + comboPartyName.Text + "'"));
                    lblgstin.Text = "GSTIN: " + gstin;

                }

            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private void comboCompanyName_SelectedIndexChanged_1(object sender, EventArgs e)
        {
            LoadMRNGodownList(); // MRN-GODOWN
            mmCommonFunction.LoadVendorUnlock(comboPartyName, comboCompanyName.Text, dateTimePicker1.Value);
        }

        private void button1_Click(object sender, EventArgs e)
        {
            string pono = "";
            for (int i = 0; i < checkedListBox1.CheckedItems.Count; i++)
            {
                pono += checkedListBox1.CheckedItems[i].ToString() + ",";
            }
            if (pono.Length > 0)
            {
                pono = pono.Substring(0, pono.Length - 1);
                TabClass.OpenForm(new frmInwardCompletePO(pono, comboPartyName.Text));
            }
        }

    }
}
