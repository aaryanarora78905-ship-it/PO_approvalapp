using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Text;
using System.Windows.Forms;
using DataGridViewAutoFilter;
using System.IO;


namespace ERP
{
    public partial class FrmMISOutsideRollEntry : Form
    {
        bool isclear = false;
        int CurrentSelectedRow = 0;
        public string Prefixcode = "";
        public string sysdate = "";
        public string productioncode = "";
        public double RollIndex = 1000;
        public bool isdoubleclick = false;
        public bool isgrid = false;
        DataTable dtRollDtl;
        public int srno = 0;

        string ProdCode = "";
        DataTable dtOrderMaster;
        public FrmMISOutsideRollEntry()
        {
            InitializeComponent();
            Form_Load();
        }
        public FrmMISOutsideRollEntry(string RollNo)
        {
            InitializeComponent();
            Form_Load();
        }

        private void Form_Load()
        {
            try
            {
                dateLoomEntry.Format = DateTimePickerFormat.Custom;
                //dateLoomEntry.CustomFormat = "MM/dd/yyyy";
                dateLoomEntry.CustomFormat = Tools.ToolsCommonFunction.ERPDateSettings();
                dateLoomEntry.MaxDate = DateTime.Now;
                dateLoomEntry.MinDate = ProductionCommonFunction.ERPBackDateSettings();

                sysdate = dateLoomEntry.Value.ToString("yyyy-MM-dd");

                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {

                    if (Database.OpenConnection(Utility.MaterialConnectionString))
                    {
                        comboCompanyName.DataSource = ProductionCommonFunction.GetCompanyList();
                        comboCompanyName.DisplayMember = ProductionCommonVariables.FieldName.CompanyName;
                        comboCompanyName.ValueMember = ProductionCommonVariables.FieldName.IndentCode;
                    }
                    comboCompanyName.SelectedIndex = -1;
                    comboCompanyName.Text = frmDefaultVale.CompanyName;
                    ProdCode = comboCompanyName.SelectedValue.ToString();
                    //Changed By Rikin on 24-Sep-2014
                    //comboPartyName.DataSource = ProductionCommonFunction.GetInternalVendor();
                    //comboPartyName.ValueMember = "firmname";
                    //comboPartyName.DisplayMember = "firmname";
                }

                if (comboPartyName.Items.Count > 0)
                    comboPartyName.SelectedIndex = 0;
                fillData();

                buttonUpdate.Enabled = false;
                //buttonDelete.Enabled = false;
                BindGrid();
                if (FrmMain.UserName.ToUpper() == "ERP")
                {
                    comboMRNNo.Items.Add("Only ERP");
                }

            }
            catch (Exception ex)
            {
                ErrorMessageBox.Show(ex);
            }
        }


        void getrollno()
        {
            try
            {
                string preRollNo = "";// added byy Rikin on 21-11-2014 to increment rollno form previous roll no
                string NewRollNo = "";// added byy Rikin on 21-11-2014 to increment rollno form previous roll no
                double RollIndx = 0;// added byy Rikin on 21-11-2014 to increment rollno form previous roll no
                //  int minus = 1;
                for (int i = 0; i < dataGridView1.Rows.Count - 1; i++)
                {
                    if (i == 0 && (Convert.ToString(dataGridView1.Rows[i].Cells[2].Value) == ""))
                    {
                        dataGridView1.Rows[i].Cells[2].Value = ProductionCommonFunction.RollNo(comboCompanyName.Text, "OutLoom", ProdCode, Convert.ToDateTime(dateLoomEntry.Value));
                    }
                    else if (i != 0 && (Convert.ToString(dataGridView1.Rows[i].Cells[2].Value) == ""))
                    {
                        preRollNo = dataGridView1.Rows[i - 1].Cells[2].FormattedValue.ToString();
                        RollIndx = Utility.SafeConvertToDouble(preRollNo.Substring(preRollNo.Length - 5));
                        NewRollNo = preRollNo.Substring(0, preRollNo.Length - 5) + "" + string.Format("{0:00000.#}", RollIndx + 1);

                        dataGridView1.Rows[i].Cells[2].Value = NewRollNo;// dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex - 1].Cells[1].Value;
                    }
                }

            }
            catch (Exception ex)
            {
                ErrorMessageBox.Show(ex);
            }

        }
        private void FrmMISOutsideRollEntry_Load(object sender, EventArgs e)
        {

        }
        private void BindGrid()
        {
            if (Database.OpenConnection_Adapter(Utility.MaterialConnectionString))
            {
                DateTime currentdatetime = dateLoomEntry.Value;
                DateTime firstdate = new DateTime(currentdatetime.Year, currentdatetime.Month, 1);
                Database.myadapter = Database.GetAdapterCommand("select TOP 500 * from MISOutsideRollEntry with (nolock) where companyname = '"
                    + comboCompanyName.Text + "'  and sysdate >= '" + firstdate.ToString("yyyy-MM-dd") + "' order by transid desc");
                DataSet dataset1 = new DataSet();
                Database.myadapter.Fill(dataset1, "MISOutsideRollEntry");

                BindingSource datasource = new BindingSource(dataset1.Tables[0], null);
                dataGridView2.DataSource = datasource;

                // Add the AutoFilter header cell to each column.
                foreach (DataGridViewColumn col in dataGridView2.Columns)
                {
                    col.HeaderCell = new
                        DataGridViewAutoFilterColumnHeaderCell(col.HeaderCell);
                }
            }

        }
        void fillData()
        {

            if (Database.OpenConnection(Utility.MaterialConnectionString))
            {
                DataTable dt = ProductionCommonFunction.GetSector();
                DtSector.DataSource = dt;
                DtSector.ValueMember = "sectorname";
                DtSector.DisplayMember = "sectorname";

                DataTable dt1 = ProductionCommonFunction.GetMisColor();
                DtColour.DataSource = dt1;
                DtColour.ValueMember = "color";
                DtColour.DisplayMember = "color";

                ColFGCode.DataSource = Database.GetDataTable("select distinct itemcode,ItemName from item  where (((GroupName like '%Fabric%'  or GroupName ='LDPE/LLDPE Bags') and MISCATEGORY='SF' and (itemname not like '%cutpc%'  )) OR MISGRUPITEM='PE Film' ) and todate is null and CompanyName='" + comboCompanyName.Text + "'");
                ColFGCode.DisplayMember = "ItemName";
                ColFGCode.ValueMember = "ItemCode";
            }


            DataTable dt2 = ProductionCommonFunction.GetFIBCPartyName(comboCompanyName.Text);
            dtOrderMaster = dt2.Copy();
            DtPartyName.DataSource = dt2.DefaultView.ToTable(true, "PartyName");
            DtPartyName.ValueMember = "PartyName";
            DtPartyName.DisplayMember = "PartyName";

            dtinvno.DataSource = dt2.DefaultView.ToTable(true, "PONO");
            dtinvno.ValueMember = "PONO";
            dtinvno.DisplayMember = "PONO";
        }

        private void buttonInitialize_Click(object sender, EventArgs e)
        {
            dateLoomEntry.Format = DateTimePickerFormat.Custom;
            dateLoomEntry.CustomFormat = Tools.ToolsCommonFunction.ERPDateSettings();
            dateLoomEntry.MinDate = ProductionCommonFunction.ERPBackDateSettings();
            dateLoomEntry.MaxDate = DateTime.Now.Date;
            dateLoomEntry.Value = DateTime.Now.Date;

            isclear = true;
            dataGridView1[0, 0].ReadOnly = false;
            if (dataGridView1.Rows.Count > 0)
            {
                dataGridView1.Rows.Clear();
            }
            isclear = false;
            //buttonDelete.Enabled = false;
            buttonSave.Enabled = true;
            isdoubleclick = false;
            buttonUpdate.Enabled = false;
            dateLoomEntry.Enabled = true;
            comboPartyName.Enabled = true;
            textInvno.Text = "";
        }

        public bool Validate()
        {
            try
            {
                double TotalNetwt = 0;

                for (int i = 0; i < dataGridView1.Rows.Count - 1; i++)
                {
                    if (dataGridView1.Rows[i].Cells["dtPartyRollNo"].FormattedValue.ToString().ToUpper() == dataGridView1.Rows[i + 1].Cells["dtPartyRollNo"].FormattedValue.ToString().ToUpper())
                    {
                        MessageBox.Show("Party Roll No Same.");
                        return false;

                    }
                    if (Convert.ToString(dataGridView1.Rows[i].Cells[ColFGCode.Index].Value).Length == 0)
                    {
                        MessageBox.Show("Please Select FG Code");
                        dataGridView1.Rows[i].Selected = true;
                        return false;

                    }
                    if (comboMRNNo.Text == "MRN")
                    {
                        if (Convert.ToString(dataGridView1.Rows[i].Cells[ColFGCode.Index].Value) != Convert.ToString(comboItem.SelectedValue))
                        {
                            MessageBox.Show("Please Select Proper FG Code");
                            dataGridView1.Rows[i].Selected = true;
                            return false;

                        }
                    }
                    TotalNetwt += Utility.SafeConvertToDouble(dataGridView1.Rows[i].Cells[dtNetWt.Index].Value);

                }

                if (comboMRNNo.Text == "MRN")
                {
                    if (Math.Round(TotalNetwt, FrmMain.ERPQtyDigit) != Math.Round(Utility.SafeConvertToDouble(txtMRNQty.Text), FrmMain.ERPQtyDigit))
                    {
                        MessageBox.Show("Netwt is not match with MRN Qty");
                        return false;
                    }
                    //check with Items in 
                }
                else
                {
                    if (comboMRNNo.Text == "Only ERP")
                    {

                    }
                    else
                    {
                        if (Math.Round(TotalNetwt, FrmMain.ERPQtyDigit) > Math.Round(Utility.SafeConvertToDouble(txtMRNQty.Text), FrmMain.ERPQtyDigit))
                        {
                            MessageBox.Show("Netwt is not match with MRN Qty");
                            return false;
                        }
                    }
                }
                return true;
            }
            catch (Exception)
            {
                return false;
                throw;
            }
        }

        private void buttonSave_Click(object sender, EventArgs e)
        {
            try
            {
                double size = 0;
                string type = "";
                string value = "";
                string ItemWIPCode = "";
                bool ismarketing = true;
                bool isblank = false;
                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    if (comboMRNNo.Text.Length == 0)
                    {
                        MessageBox.Show("Select MRN option");
                        return;
                    }
                    if (comboMRNNo.Text != "MRN")
                    {
                        ItemWIPCode = Convert.ToString(Database.GetExecuteNonQueryCommand_retrun("Select itemcode from MaterialProcessing.dbo.itemCodes where itemname='" + comboMRNNo.Text + "'"));
                    }
                }
                if (Validate())
                {
                    #region Check For FG Code
                    for (int i = 0; i < dataGridView1.Rows.Count - 1; i++)
                    {
                        if (Convert.ToString(dataGridView1.Rows[i].Cells[ColFGCode.Index].Value).Length == 0)
                        {
                            MessageBox.Show("Please Select FG Code");
                            return;
                        }
                        #region Check Item availble in Warehouse or not
                        int Rec = Convert.ToInt32(Database.GetExecuteNonQueryCommand_retrun("Select count(*) from Warehouse where itemcode='" +
                            dataGridView1.Rows[i].Cells[ColFGCode.Index].Value + "' and companyname='" + comboCompanyName.Text + "' and  " +
                            " warehousename='Roll Material Godown'"));
                        if (Rec == 0)
                        {

                            Database.GetExecuteNonQueryCommand("Insert into warehouse (ItemCode,ItemName,GroupName,Deptt,Minlevel,Maxlevel,ReOrder,Unit,StkInHand,TypeVendor,NameVendor,EmailVendor,QtyOrder,MnthlyConsum,Rate,CompanyName,LoginName,Dummy1,OpeningStock,SubGroupName,WareHouseName) " +
                                "select ItemCode,ItemName,GroupName,Deptt,Minlevel,Maxlevel,ReOrder,Unit,0 StkInHand,TypeVendor,NameVendor,EmailVendor,QtyOrder,MnthlyConsum,Rate,CompanyName,LoginName,Dummy1,OpeningStock,SubGroupName,'Roll Material Godown' from item where itemcode='" +
                                dataGridView1.Rows[i].Cells[ColFGCode.Index].Value + "' and companyname='" + comboCompanyName.Text + "'");
                        }
                        #endregion
                    }
                    #endregion

                    for (int i = 0; i < dataGridView1.Rows.Count - 1; i++)
                    {

                        //dataGridView1["dtGrossWt", i].FormattedValue + ","
                        //                                            + dataGridView1["dtTareWt", i].FormattedValue + ","
                        //                                            + dataGridView1["dtNetWt", i].FormattedValue
                        dataGridView1["dtNetWt", i].Value = (Convert.ToDouble(dataGridView1["dtGrossWt", i].FormattedValue) - Convert.ToDouble(dataGridView1["dtTareWt", i].FormattedValue)).ToString();

                        if (dataGridView1.Rows[i].Cells[0].FormattedValue.ToString() == "" || dataGridView1.Rows[i].Cells[1].FormattedValue.ToString() == "" ||
                            dataGridView1.Rows[i].Cells[2].FormattedValue.ToString() == "" || dataGridView1.Rows[i].Cells[3].FormattedValue.ToString() == "" ||
                            dataGridView1.Rows[i].Cells[4].FormattedValue.ToString() == "" || dataGridView1.Rows[i].Cells[5].FormattedValue.ToString() == "" ||
                            dataGridView1.Rows[i].Cells[6].FormattedValue.ToString() == "" || dataGridView1.Rows[i].Cells[7].FormattedValue.ToString() == "" ||
                            dataGridView1.Rows[i].Cells[8].FormattedValue.ToString() == "" || dataGridView1.Rows[i].Cells[11].FormattedValue.ToString() == "" ||
                           dataGridView1.Rows[i].Cells[13].FormattedValue.ToString() == "" || dataGridView1.Rows[i].Cells[14].FormattedValue.ToString() == "" ||
                           dataGridView1.Rows[i].Cells[15].FormattedValue.ToString() == "" || dataGridView1.Rows[i].Cells[16].FormattedValue.ToString() == "" ||
                           dataGridView1.Rows[i].Cells[17].FormattedValue.ToString() == "" || dataGridView1.Rows[i].Cells[18].FormattedValue.ToString() == "" ||
                           dataGridView1.Rows[i].Cells[19].FormattedValue.ToString() == "" || Convert.ToString(dataGridView1.Rows[i].Cells[ColFGCode.Index].Value).Length == 0
                            )
                            isblank = true;

                    }
                    if (isblank)
                        MessageBox.Show("Filed is Blank , please fill");
                    else
                    {
                        if (ismarketing)
                        {
                            if (Convert.ToDouble(dataGridView1.Rows[0].Cells[13].Value) != 0)
                            {
                                value = Convert.ToString(dataGridView1.Rows[0].Cells[11].Value);
                                string[] substring = value.Split(' ');
                                size = Convert.ToDouble(substring[1]);
                                type = substring[2];
                                if (size > 0)
                                {

                                    dataGridView1.Rows[0].Cells[16].Value = Convert.ToDouble(dataGridView1.Rows[0].Cells[14].Value) - Convert.ToDouble(dataGridView1.Rows[0].Cells[15].Value);
                                    dataGridView1.Rows[0].Cells[17].Value = (Convert.ToDouble(dataGridView1.Rows[0].Cells[16].Value) / Convert.ToDouble(dataGridView1.Rows[0].Cells[13].Value)) * 1000;
                                    if (type.ToString().Trim() == "FLAT")
                                        dataGridView1.Rows[0].Cells[18].Value = (Convert.ToDouble(dataGridView1.Rows[0].Cells[17].Value) / size) * 100;
                                    else if (type.ToString().Trim() == "FLAT-GZT")

                                        dataGridView1.Rows[0].Cells[18].Value = (Convert.ToDouble(dataGridView1.Rows[0].Cells[17].Value) / size) * 100;
                                    else
                                        dataGridView1.Rows[0].Cells[18].Value = (Convert.ToDouble(dataGridView1.Rows[0].Cells[17].Value) / (size * 2)) * 100;
                                    dataGridView1.Rows[0].Cells[18].Value = Math.Round(Convert.ToDouble(dataGridView1.Rows[0].Cells[18].Value), 2);
                                    dataGridView1.Rows[0].Cells[17].Value = Math.Round(Convert.ToDouble(dataGridView1.Rows[0].Cells[17].Value), 2);
                                    if (dataGridView1.Rows[0].Cells[19].Value.ToString().Trim() == "")
                                    {
                                        dataGridView1.Rows[0].Cells[19].Value = ".";
                                    }
                                }
                            }
                            double Groupsrno = 0;
                            bool isentry = true;
                            if (Database.OpenConnection(Utility.MaterialConnectionString))
                            {
                                string preRollNo = ProductionCommonFunction.RollNo(comboCompanyName.Text, "OutLoom", ProdCode, Convert.ToDateTime(dateLoomEntry.Value));
                                string NewRollNo = "";

                                try
                                {
                                    Database.BeginTransaction();
                                    Groupsrno = Utility.SafeConvertToDouble(Database.ExecuteScalar("select ISNULL(MAX(groupsrno),0)+1 from MISOutsideRollEntry "));

                                    //    Groupsrno = Groupsrno + 1;
                                    for (int i = 0; i < dataGridView1.Rows.Count - 1; i++)
                                    {
                                        //RollIndexNo++;
                                        RollIndex = Utility.SafeConvertToDouble(preRollNo.Substring(preRollNo.Length - 5));

                                        if (dataGridView1.Rows[i].Cells[2].FormattedValue.ToString() != "" && dataGridView1.Rows[i].Cells[1].FormattedValue.ToString() != "")
                                        {
                                            string NewRollNo1 = "";
                                            string iscoated = Convert.ToString(dataGridView1.Rows[i].Cells["dtIsCoated"].Value);
                                            if (iscoated.ToString().ToUpper() == "YES")
                                            {
                                                NewRollNo1 = preRollNo + "L";
                                            }
                                            else
                                            {
                                                NewRollNo1 = preRollNo;
                                            }
                                            string invNo = Convert.ToString(dataGridView1["InvNo", i].Value);
                                            invNo = (invNo.Length == 0 ? textInvno.Text : invNo);
                                            Database.GetExecuteNonQueryCommand("insert into MISOutsideRollEntry (Material, PartyRollNo, RollNo, Size, Type, ReqGSM, Colour, " +
                                                " Sector, Mesh, PartyName, MarketingInvNo, Quality, IsCoated, Metre, GrossWt, TareWt, NetWt, ActualGPM, ActualGSM, Remarks, " +
                                                " Companyname, FromPartyName, InvNo, Sysdate, UserName, GroupSrno, RollIndex,FGItemCode,StoreInwardNo) values('"
                                            + dataGridView1["dtMaterial", i].FormattedValue + "','"
                                            + dataGridView1["dtPartyRollNo", i].FormattedValue + "','" + NewRollNo1 + "',"
                                            + dataGridView1["dtSize", i].FormattedValue + ",'"
                                            + dataGridView1["dtType", i].FormattedValue + "','"
                                            + dataGridView1["dtReqGsm", i].FormattedValue + "','"
                                            + dataGridView1["DtColour", i].FormattedValue + "','"
                                            + dataGridView1["DtSector", i].FormattedValue + "','"
                                            + dataGridView1["dtMesh", i].FormattedValue + "','"
                                            + dataGridView1["DtPartyName", i].FormattedValue + "','"
                                            + dataGridView1["dtinvno", i].FormattedValue + "','"
                                            + dataGridView1["dtQuality", i].FormattedValue + "','"
                                            + dataGridView1["dtIsCoated", i].FormattedValue + "',"
                                            + dataGridView1["dtMetre", i].FormattedValue + ","
                                            + dataGridView1["dtGrossWt", i].FormattedValue + ","
                                            + dataGridView1["dtTareWt", i].FormattedValue + ","
                                            + dataGridView1["dtNetWt", i].FormattedValue + ","
                                            + dataGridView1["dtActualGpm", i].FormattedValue + ",'"
                                            + dataGridView1["dtActualGsm", i].FormattedValue + "','"
                                            + dataGridView1["dtRemarks", i].FormattedValue + "','"
                                            + comboCompanyName.Text + "','"
                                            + comboPartyName.Text + "','"
                                            + invNo + "','"
                                            + dateLoomEntry.Value.ToString("yyyy-MM-dd") + "','"
                                            + FrmMain.UserName + "',"
                                            + Groupsrno + "," + RollIndex + ",'"
                                            + Convert.ToString(dataGridView1.Rows[i].Cells[ColFGCode.Index].Value) + "','" +
                                            (comboMRNNo.Text.ToUpper() == "MRN" ? textInvno.SelectedValue : comboMRNNo.Text) + "')");

                                            Database.GetExecuteNonQueryCommand("Update MISRollforDespatch set isFreeze='true' where transid='"
                                                + dataGridView1.Rows[i].Cells[DtTransid.Index].FormattedValue + "'");

                                            int transid = Convert.ToInt32(Database.GetExecuteNonQueryCommand_retrun("select max(transid) from MISOutsideRollEntry"));
                                            if (dataGridView1["dtIsCoated", i].FormattedValue.ToString().ToLower() == "yes")
                                                ProductionCommonFunction.InsertStockJournal(transid, dateLoomEntry.Value, comboCompanyName.Text, "OProduction", Convert.ToString(dataGridView1.Rows[i].Cells[ColFGCode.Index].FormattedValue),
                                                Convert.ToDouble(dataGridView1["dtNetWt", i].FormattedValue), 0, 0, "KGS", frmDefaultVale.Year, transid, transid, Convert.ToString(dataGridView1.Rows[i].Cells[ColFGCode.Index].Value), NewRollNo1, "OLoom");
                                            else
                                                ProductionCommonFunction.InsertStockJournal(transid, dateLoomEntry.Value, comboCompanyName.Text, "OProduction", Convert.ToString(dataGridView1.Rows[i].Cells[ColFGCode.Index].FormattedValue),
                                                Convert.ToDouble(dataGridView1["dtNetWt", i].FormattedValue), 0, 0, "KGS", frmDefaultVale.Year, transid, transid, Convert.ToString(dataGridView1.Rows[i].Cells[ColFGCode.Index].Value), NewRollNo1, "OLoom");

                                            //add rack and stand no
                                            string newstandno = Convert.ToString(dataGridView1.Rows[i].Cells[colnewstandno.Index].Value);
                                            string newrackno = Convert.ToString(dataGridView1.Rows[i].Cells[COLnewrackno.Index].Value);
                                            Database.GetExecuteNonQueryCommand("update prod_rmd_inout set newstandno='" + newstandno + "',newrackno='" + newrackno + "'  where vitemcode='" + NewRollNo1 +
                                                "' and vToGodown='Roll Material Godown' and vType = 'Loom' and vcompanyname='" + comboCompanyName.Text + "'");
                                            //

                                            Database.GetExecuteNonQueryCommand("Update Warehouse set stkinHand=Round(stkinHand + "
                                                + ProductionCommonFunction.SafeConvertToDouble(dataGridView1["dtNetWt", i].FormattedValue)
                                                + ",2) where CompanyName='" + comboCompanyName.Text + "' and WarehouseName='Roll Material Godown' and ItemCode='"
                                                + Convert.ToString(dataGridView1.Rows[i].Cells[ColFGCode.Index].Value) + "'");

                                            if (comboMRNNo.Text == "FIBC WIP")
                                            {
                                                Database.GetExecuteNonQueryCommand("Update Warehouse set stkinHand=Round(stkinHand - "
                                                + ProductionCommonFunction.SafeConvertToDouble(dataGridView1["dtNetWt", i].FormattedValue)
                                                + ",2) where CompanyName='" + comboCompanyName.Text + "' and WarehouseName='FIBC Bag Godown' and ItemCode='"
                                                + ItemWIPCode + "'");
                                            }
                                            else if (comboMRNNo.Text == "Small Bags WIP")
                                            {
                                                Database.GetExecuteNonQueryCommand("Update Warehouse set stkinHand=Round(stkinHand - "
                                                + ProductionCommonFunction.SafeConvertToDouble(dataGridView1["dtNetWt", i].FormattedValue)
                                                + ",2) where CompanyName='" + comboCompanyName.Text + "' and WarehouseName='Small Bag Godown' and ItemCode='"
                                                + ItemWIPCode + "'");
                                            }
                                            RollIndex++;
                                            NewRollNo = preRollNo.Substring(0, preRollNo.Length - 5) + "" + (string.Format("{0:00000.#}", RollIndex));
                                            preRollNo = NewRollNo;
                                        }
                                    }
                                    Database.CommitTransaction();
                                }
                                catch (Exception er)
                                {
                                    Database.RollBackTransaction();
                                    throw new ERPErrorException(er.Message);
                                }
                                Database.Closeconnection();
                                isentry = true;
                                if (isentry)
                                {
                                    Utility.UserInformation("Save ", "ROLL Entry " + dateLoomEntry.Value.ToString("yyyy-MM-dd") + "is Saved for GROUPSRNO " + Groupsrno);
                                    MessageBox.Show("Data Saved Succesfully");
                                    isclear = true;
                                    dataGridView1.Rows.Clear();
                                    isclear = false;
                                    //dataGridView1.Rows.Clear();
                                }
                            }
                        }
                        else
                        {
                            MessageBox.Show("Please select proper marketing order no");
                        }
                        BindGrid();
                        comboMRNNo.Text = "";
                        comboMRNNo.SelectedIndex = -1;
                        chkInvoiceList.Items.Clear();
                        chkInvoiceList.Text = "";
                    }
                }
                //}
            }
            catch (Exception ex)
            {

                ErrorMessageBox.Show(ex);
            }
        }

        private void dataGridView1_KeyDown(object sender, KeyEventArgs e)
        {
            try
            {
                if (e.KeyData == Keys.F6)
                {
                    if (this.dataGridView1.CurrentCell.RowIndex - 1 > -1)
                    {
                        int rowIndex = this.dataGridView1.CurrentCell.RowIndex;
                        for (int i = 0; i <= 0; i++)
                            this.dataGridView1[i, rowIndex].Value = this.dataGridView1[i, rowIndex - 1].Value;
                        for (int i = 3; i <= 9; i++)
                            this.dataGridView1[i, rowIndex].Value = this.dataGridView1[i, rowIndex - 1].Value;
                        for (int i = 11; i <= 14; i++)
                            this.dataGridView1[i, rowIndex].Value = this.dataGridView1[i, rowIndex - 1].Value;
                    }
                }

                if (e.KeyData == Keys.F8)
                {
                    float rowIndex = this.dataGridView1.CurrentCell.RowIndex;
                    if (rowIndex < 0)
                        return;

                    CurrentSelectedRow = this.dataGridView1.CurrentCell.RowIndex;

                }


                if (e.KeyData == Keys.F9)
                {
                    //if (this.dataGridView1.CurrentCell.RowIndex - 1 > -1)
                    if (this.dataGridView1.CurrentCell.RowIndex > -1)
                    {
                        string Material = this.dataGridView1.Rows[CurrentSelectedRow].Cells["dtMaterial"].Value.ToString();
                        string PartyRollNo = this.dataGridView1.Rows[CurrentSelectedRow].Cells["dtPartyRollNo"].Value.ToString();
                        string RollNo = this.dataGridView1.Rows[CurrentSelectedRow].Cells["dtRollNo"].Value.ToString();
                        if ((Material.ToString() == string.Empty) || (PartyRollNo.ToString() == string.Empty) || (RollNo.ToString() == string.Empty))
                            return;


                        this.dataGridView1.Rows.Add();

                        //int rowIndex = this.dataGridView1.CurrentCell.RowIndex;
                        int rowIndex = this.dataGridView1.Rows.Count - 2;
                        for (int i = 0; i <= 0; i++)
                            this.dataGridView1[i, rowIndex].Value = this.dataGridView1[i, CurrentSelectedRow].Value;
                        for (int i = 3; i <= 9; i++)
                            this.dataGridView1[i, rowIndex].Value = this.dataGridView1[i, CurrentSelectedRow].Value;
                        for (int i = 11; i <= 14; i++)
                            this.dataGridView1[i, rowIndex].Value = this.dataGridView1[i, CurrentSelectedRow].Value;

                        if (!isdoubleclick)
                        {
                            getrollno();
                        }

                        //this.dataGridView1.Rows[rowIndex].Selected = true;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("dataGridView1_KeyDown : " + ex.Message);
            }
        }

        private void dataGridView1_CurrentCellChanged(object sender, EventArgs e)
        {
            if (dataGridView1.CurrentCell == null
                || dataGridView1.CurrentCell.RowIndex == -1)
                return;
            try
            {
                if (!isclear)
                {
                    if (!isdoubleclick)
                    {
                        if (dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[0].Value != null)
                        {
                            if (dataGridView1.CurrentRow.Index == 0)
                                dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[2].Value = ProductionCommonFunction.RollNo(comboCompanyName.Text, "OutLoom", ProdCode, Convert.ToDateTime(dateLoomEntry.Value));
                            else
                            {// added byy Rikin on 21-11-2014 to increment rollno form previous roll no
                                getrollno();
                            }
                        }
                    }

                    // if (dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Index != 0)
                    //{
                    if (Convert.ToString(dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[9].Value) != "")
                    {
                        //dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[9].Value = dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex - 1].Cells[9].Value;
                        //dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[10].Value = dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex - 1].Cells[10].Value;


                        DataTable dt = new DataTable();
                        DataTable C = new DataTable();
                        DataGridViewComboBoxCell Col1 = (DataGridViewComboBoxCell)dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[9];
                        DataGridViewComboBoxCell Col2 = (DataGridViewComboBoxCell)dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[10];


                        dt = dtOrderMaster.Copy();
                        dt.DefaultView.RowFilter = "PartyName='" + Col1.FormattedValue + "'";
                        C = dt.DefaultView.ToTable(true, "PONO");
                        C.Rows.Add("N.A.");

                        Col2.DataSource = C;// dt.DefaultView.ToTable(true, "PONO");
                        Col2.DisplayMember = "PONO";
                        Col2.ValueMember = "PONO";

                    }

                    //}

                    if (dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[0].FormattedValue.ToString().Trim() != ""
                                      && dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[1].FormattedValue.ToString().Trim() != ""
                                      && dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[2].FormattedValue.ToString().Trim() != "" &&
                                       dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[3].FormattedValue.ToString().Trim() != "" &&
                                       dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[4].FormattedValue.ToString().Trim() != "" &&
                                       dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[6].FormattedValue.ToString().Trim() != "")
                    {

                        dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[11].Value = dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[0].Value + " " +
                            dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[3].Value + " " + dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[4].Value + " " +
                            dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[6].Value;
                    }


                    if (dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[0].FormattedValue.ToString().Trim() != ""
                                      && dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[1].FormattedValue.ToString().Trim() != ""
                                       && dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[2].FormattedValue.ToString().Trim() != "" &&
                                       dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[3].FormattedValue.ToString().Trim() != "" &&
                                       dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[4].FormattedValue.ToString().Trim() != "" &&
                                       dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[6].FormattedValue.ToString().Trim() != "" &&
                                       dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[7].FormattedValue.ToString().Trim() != "" &&
                                       dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[8].FormattedValue.ToString().Trim() != "" &&
                                       dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[11].FormattedValue.ToString().Trim() != "" &&
                                       dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[12].FormattedValue.ToString().Trim() != "" &&
                                       dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[13].FormattedValue.ToString().Trim() != "" &&
                                       dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[14].FormattedValue.ToString().Trim() != "")
                    {
                        dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[16].Value = Convert.ToDouble(dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[14].Value) - Convert.ToDouble(dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[15].Value);
                        dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[17].Value = (Convert.ToDouble(dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[16].Value) / Convert.ToDouble(dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[13].Value)) * 1000;
                        if (dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[4].Value.ToString().Trim() == "FLAT")
                            dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[18].Value = (Convert.ToDouble(dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[17].Value) / Convert.ToDouble(dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[3].Value)) * 100;
                        else if (dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[4].Value.ToString().Trim() == "FLAT-GZT")
                            dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[18].Value = (Convert.ToDouble(dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[17].Value) / Convert.ToDouble(dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[3].Value)) * 100;
                        else
                            dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[18].Value = (Convert.ToDouble(dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[17].Value) / (Convert.ToDouble((dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[3].Value)) * 2)) * 100;
                        dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[17].Value = Math.Round(Convert.ToDouble(dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[17].Value), 2);
                        dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[18].Value = Math.Round(Convert.ToDouble(dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[18].Value), 2);
                        if (dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[19].FormattedValue.ToString().Trim() == "")
                        {
                            dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[19].Value = ".";
                        }
                    }
                }


            }
            catch (Exception ex)
            {
                ErrorMessageBox.Show(ex);
            }
        }


        private void dataGridView2_DoubleClick(object sender, EventArgs e)
        {
            dateLoomEntry.MaxDate = DateTimePicker.MaximumDateTime;
            dateLoomEntry.MinDate = DateTimePicker.MinimumDateTime;

            dateLoomEntry.Enabled = false;
            comboPartyName.Enabled = false;
            isdoubleclick = true;
            buttonSave.Enabled = false;
            buttonUpdate.Enabled = true;
            //buttonDelete.Enabled = true;
            if (dataGridView1.Rows.Count >= 2)
                dataGridView1.Rows.Clear();

            try
            {
                dataGridView1[0, 0].ReadOnly = true;
                dataGridView1[0, 0].Value = dataGridView2[0, dataGridView2.CurrentRow.Index].Value.ToString();
                dataGridView1[1, 0].Value = dataGridView2[1, dataGridView2.CurrentRow.Index].Value.ToString();
                dataGridView1[2, 0].Value = dataGridView2[2, dataGridView2.CurrentRow.Index].Value.ToString();
                dataGridView1[3, 0].Value = dataGridView2[3, dataGridView2.CurrentRow.Index].Value.ToString();
                dataGridView1[4, 0].Value = dataGridView2[4, dataGridView2.CurrentRow.Index].Value.ToString();
                dataGridView1[5, 0].Value = dataGridView2[5, dataGridView2.CurrentRow.Index].Value.ToString();
                dataGridView1[6, 0].Value = dataGridView2[6, dataGridView2.CurrentRow.Index].Value.ToString();
                dataGridView1[7, 0].Value = dataGridView2[7, dataGridView2.CurrentRow.Index].Value.ToString();
                dataGridView1[8, 0].Value = dataGridView2[8, dataGridView2.CurrentRow.Index].Value.ToString();
                dataGridView1[9, 0].Value = dataGridView2[9, dataGridView2.CurrentRow.Index].Value.ToString();
                dataGridView1[10, 0].Value = dataGridView2[10, dataGridView2.CurrentRow.Index].Value.ToString();
                dataGridView1[11, 0].Value = dataGridView2[11, dataGridView2.CurrentRow.Index].Value.ToString();
                dataGridView1[12, 0].Value = dataGridView2[12, dataGridView2.CurrentRow.Index].Value.ToString();
                dataGridView1[13, 0].Value = dataGridView2[13, dataGridView2.CurrentRow.Index].Value.ToString();
                dataGridView1[14, 0].Value = dataGridView2[14, dataGridView2.CurrentRow.Index].Value.ToString();
                dataGridView1[15, 0].Value = dataGridView2[15, dataGridView2.CurrentRow.Index].Value.ToString();
                dataGridView1[16, 0].Value = dataGridView2[16, dataGridView2.CurrentRow.Index].Value.ToString();
                dataGridView1[17, 0].Value = dataGridView2[17, dataGridView2.CurrentRow.Index].Value.ToString();
                dataGridView1[18, 0].Value = dataGridView2[18, dataGridView2.CurrentRow.Index].Value.ToString();
                dataGridView1[19, 0].Value = dataGridView2[19, dataGridView2.CurrentRow.Index].Value.ToString();

                dataGridView1[ColFGCode.Index, 0].Value = Convert.ToString(dataGridView2["FGItemCode", dataGridView2.CurrentRow.Index].Value);


                comboPartyName.Text = dataGridView2[21, dataGridView2.CurrentRow.Index].Value.ToString();
                textInvno.Text = dataGridView2[22, dataGridView2.CurrentRow.Index].Value.ToString();
                srno = Convert.ToInt32(Utility.ConverttoInt(dataGridView2[26, dataGridView2.CurrentRow.Index].Value.ToString()));

                dateLoomEntry.Value = (DateTime)dataGridView2[23, dataGridView2.CurrentRow.Index].Value;

            }


            catch (Exception ex)
            {
                ErrorMessageBox.Show(ex);
            }

        }

        private void buttonUpdate_Click(object sender, EventArgs e)
        {
            try
            {

                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    bool alreadyissue = false;

                    Database.myreader = Database.GetExecuteReaderCommand(" select rollno from (select RollNo from MISrollissue with(nolock) where companyname = '" + comboCompanyName.Text + "' "
                                        + "     union all "
                                        + " select URollNo from MISLaminationentry with(nolock) where companyname = '" + comboCompanyName.Text + "' "
                                        + "     union all "
                                        + " select uRollNo from MISreformationentry with(nolock) where companyname = '" + comboCompanyName.Text + "' "
                                        + "     union all "
                                        + " select RollNo from MISrollfordespatch with(nolock) where companyname = '" + comboCompanyName.Text + "' "
                                        + "     ) as temp where rollno = '" + dataGridView1.Rows[0].Cells[2].FormattedValue.ToString() + "'");
                    if (Database.myreader.Read())
                        alreadyissue = true;
                    Database.myreader.Close();

                    if (!alreadyissue)
                    {
                        double size = 0;
                        string type = "";
                        string value = "";

                        bool ismarketing = true;
                        bool isblank = false;
                        for (int i = 0; i < dataGridView1.Rows.Count - 1; i++)
                        {
                            if (dataGridView1.Rows[i].Cells[0].FormattedValue.ToString() == "" || dataGridView1.Rows[i].Cells[1].FormattedValue.ToString() == "" ||
                                dataGridView1.Rows[i].Cells[2].FormattedValue.ToString() == "" || dataGridView1.Rows[i].Cells[3].FormattedValue.ToString() == "" ||
                                dataGridView1.Rows[i].Cells[4].FormattedValue.ToString() == "" || dataGridView1.Rows[i].Cells[5].FormattedValue.ToString() == "" ||
                                dataGridView1.Rows[i].Cells[6].FormattedValue.ToString() == "" || dataGridView1.Rows[i].Cells[7].FormattedValue.ToString() == "" ||
                                dataGridView1.Rows[i].Cells[8].FormattedValue.ToString() == "" || dataGridView1.Rows[i].Cells[9].FormattedValue.ToString() == "" ||
                               dataGridView1.Rows[i].Cells[10].FormattedValue.ToString() == "" || dataGridView1.Rows[i].Cells[11].FormattedValue.ToString() == "" ||
                               dataGridView1.Rows[i].Cells[13].FormattedValue.ToString() == "" || dataGridView1.Rows[i].Cells[14].FormattedValue.ToString() == "" ||
                               dataGridView1.Rows[i].Cells[15].FormattedValue.ToString() == "" || dataGridView1.Rows[i].Cells[16].FormattedValue.ToString() == "" ||
                               dataGridView1.Rows[i].Cells[17].FormattedValue.ToString() == "" || dataGridView1.Rows[i].Cells[18].FormattedValue.ToString() == "" ||
                               dataGridView1.Rows[i].Cells[19].FormattedValue.ToString() == "")
                                isblank = true;


                        }
                        if (isblank)
                            MessageBox.Show("Filed is Blank , please fill");
                        else
                        {
                            //if (ismarketing)
                            {
                                bool blnsave = false;
                                if (Convert.ToDouble(dataGridView1.Rows[0].Cells[13].Value) != 0)
                                {
                                    value = Convert.ToString(dataGridView1.Rows[0].Cells[11].Value);
                                    string[] substring = value.Split(' ');
                                    size = Convert.ToDouble(substring[1]);
                                    type = substring[2];
                                    if (size > 0)
                                    {

                                        dataGridView1.Rows[0].Cells[16].Value = Convert.ToDouble(dataGridView1.Rows[0].Cells[14].Value) - Convert.ToDouble(dataGridView1.Rows[0].Cells[15].Value);
                                        dataGridView1.Rows[0].Cells[17].Value = (Convert.ToDouble(dataGridView1.Rows[0].Cells[16].Value) / Convert.ToDouble(dataGridView1.Rows[0].Cells[13].Value)) * 1000;
                                        if (type.ToString().Trim() == "FLAT")
                                            dataGridView1.Rows[0].Cells[18].Value = (Convert.ToDouble(dataGridView1.Rows[0].Cells[17].Value) / size) * 100;
                                        else if (type.ToString().Trim() == "FLAT-GZT")
                                            dataGridView1.Rows[0].Cells[18].Value = (Convert.ToDouble(dataGridView1.Rows[0].Cells[17].Value) / size) * 100;
                                        else
                                            dataGridView1.Rows[0].Cells[18].Value = (Convert.ToDouble(dataGridView1.Rows[0].Cells[17].Value) / (size * 2)) * 100;
                                        dataGridView1.Rows[0].Cells[18].Value = Math.Round(Convert.ToDouble(dataGridView1.Rows[0].Cells[18].Value), 2);
                                        dataGridView1.Rows[0].Cells[17].Value = Math.Round(Convert.ToDouble(dataGridView1.Rows[0].Cells[17].Value), 2);
                                        if (dataGridView1.Rows[0].Cells[19].Value.ToString().Trim() == "")
                                        {
                                            dataGridView1.Rows[0].Cells[19].Value = ".";
                                        }
                                    }
                                }

                                if (Database.OpenConnection(Utility.MaterialConnectionString))
                                {
                                    Database.BeginTransaction();

                                    for (int i = 0; i < dataGridView1.Rows.Count - 1; i++)
                                    {
                                        double TotalUpNetwt = Utility.SafeConvertToDouble(Database.GetExecuteNonQueryCommand_retrun("select netwt from MISOutsideRollEntry where Rollno='"
                                            + dataGridView1.Rows[i].Cells[dtRollNo.Index].Value + "'"));
                                        Database.GetExecuteNonQueryCommand("UPDATE WareHouse SET StkInHand = StkInHand-" + TotalUpNetwt + " WHERE CompanyName='" + comboCompanyName.Text
                                            + "' and WareHouseName='Roll Material Godown' and itemcode='" + dataGridView1.Rows[i].Cells[ColFGCode.Index].Value + "'");

                                    }

                                    Database.GetExecuteNonQueryCommand("Update Warehouse set stkinHand=Round(stkinHand - "
                                                + ProductionCommonFunction.SafeConvertToDouble(dataGridView1["dtNetWt", 0].FormattedValue)
                                                + ",2) where CompanyName='" + comboCompanyName.Text + "' and WarehouseName='Roll Material Godown' and ItemCode='"
                                                + Convert.ToString(dataGridView1.Rows[0].Cells[ColFGCode.Index].Value) + "'");

                                    blnsave = Database.GetExecuteNonQueryCommand("update MISOutsideRollEntry set Material = '"
                                        + dataGridView1[0, 0].Value + "',Size = "
                                        + dataGridView1[3, 0].Value + ",Type = '"
                                        + dataGridView1[4, 0].Value + "',ReqGSM = '"
                                        + dataGridView1[5, 0].Value + "',Colour = '"
                                        + dataGridView1[6, 0].Value + "',Sector = '"
                                        + dataGridView1[7, 0].Value + "',Mesh = '"
                                        + dataGridView1[8, 0].Value + "',PartyName = '"
                                        + dataGridView1[9, 0].Value + "',MarketingInvNo = '"
                                        + dataGridView1[10, 0].Value + "',Quality = '"
                                        + dataGridView1[11, 0].Value + "',IsCoated = '"
                                        + dataGridView1[12, 0].Value + "',Metre = "
                                        + dataGridView1[13, 0].Value + ",GrossWt = "
                                        + dataGridView1[14, 0].Value + ",TareWt = "
                                        + dataGridView1[15, 0].Value + ",NetWt = "
                                        + dataGridView1[16, 0].Value + ",ActualGPM = "
                                        + dataGridView1[17, 0].Value + ",ActualGSM = "
                                        + dataGridView1[18, 0].Value + ",Remarks = '"
                                        + dataGridView1[19, 0].Value + "',InvNo ='"
                                        + textInvno.Text + "',PartyRollNo='"
                                        + dataGridView1["dtPartyRollNo", 0].Value + "' where transid = " + srno + "");

                                    Database.GetExecuteNonQueryCommand("Update Warehouse set stkinHand=Round(stkinHand + "
                                                + ProductionCommonFunction.SafeConvertToDouble(dataGridView1["dtNetWt", 0].FormattedValue)
                                                + ",2) where CompanyName='" + comboCompanyName.Text + "' and WarehouseName='Roll Material Godown' and ItemCode='"
                                                + Convert.ToString(dataGridView1.Rows[0].Cells[ColFGCode.Index].Value) + "'");

                                    Database.CommitTransaction();
                                    Database.Closeconnection();
                                    Utility.UserInformation("Update ", "Roll Entry " + dataGridView1[2, 0].Value + "is Update for transid " + srno);
                                    if (blnsave)
                                        MessageBox.Show("Data Updated Succesfully");
                                }

                                isclear = true;
                                dataGridView1.Rows.Clear();
                                isclear = false;
                            }

                            //else
                            //    MessageBox.Show("Please select proper marketing order no");
                        }
                    }
                    else
                        MessageBox.Show("You can't update as it's already issue");

                    BindGrid();
                }
            }
            catch (Exception ex)
            {
                Database.RollBackTransaction();
                ErrorMessageBox.Show(ex);
            }
        }

        private void buttonDelete_Click(object sender, EventArgs e)
        {
            try
            {
                if (Database.OpenConnection(Utility.MaterialConnectionString))
                {
                    Database.BeginTransaction();
                    if (Database.GetExecuteNonQueryCommand("delete from MISOutsideRollEntry where transid = " + srno + ""))
                        MessageBox.Show("Data Deleted Succesfully");
                    Database.CommitTransaction();
                    Database.Closeconnection();

                    Utility.UserInformation("Delete ", "Roll Entry " + dataGridView1[2, 0].Value + "is delete for transid " + srno);
                    // dataGridView1.Rows.Clear();

                }
                isclear = true;
                dataGridView1.Rows.Clear();
                isclear = false;
                BindGrid();
            }
            catch (Exception ex)
            {
                Database.RollBackTransaction();
                ErrorMessageBox.Show(ex);
            }
        }

        private void dateLoomEntry_ValueChanged(object sender, EventArgs e)
        {
            sysdate = dateLoomEntry.Value.ToString("yyyy-MM-dd");

        }

        private void dataGridView1_UserDeletingRow(object sender, DataGridViewRowCancelEventArgs e)
        {
            isclear = true;
        }

        private void dataGridView1_UserDeletedRow(object sender, DataGridViewRowEventArgs e)
        {
            isclear = false;
        }

        private void dataGridView1_CellContentClick(object sender, DataGridViewCellEventArgs e)
        {
            try
            {
                for (int j = 0; j < dataGridView1.Rows.Count - 1; j++)
                {
                    if (dataGridView1.Rows[j].Cells[0].FormattedValue.ToString().Trim() != ""
                                             && dataGridView1.Rows[j].Cells[1].FormattedValue.ToString().Trim() != ""
                                              && dataGridView1.Rows[j].Cells[2].FormattedValue.ToString().Trim() != "" &&
                                              dataGridView1.Rows[j].Cells[3].FormattedValue.ToString().Trim() != "" &&
                                              dataGridView1.Rows[j].Cells[4].FormattedValue.ToString().Trim() != "" &&
                                              dataGridView1.Rows[j].Cells[6].FormattedValue.ToString().Trim() != "" &&
                                              dataGridView1.Rows[j].Cells[7].FormattedValue.ToString().Trim() != "" &&
                                              dataGridView1.Rows[j].Cells[8].FormattedValue.ToString().Trim() != "" &&
                                              dataGridView1.Rows[j].Cells[11].FormattedValue.ToString().Trim() != "" &&
                                              dataGridView1.Rows[j].Cells[12].FormattedValue.ToString().Trim() != "" &&
                                              dataGridView1.Rows[j].Cells[13].FormattedValue.ToString().Trim() != "" &&
                                              dataGridView1.Rows[j].Cells[14].FormattedValue.ToString().Trim() != "")
                    {
                        dataGridView1.Rows[j].Cells[16].Value = Convert.ToDouble(dataGridView1.Rows[j].Cells[14].Value) - Convert.ToDouble(dataGridView1.Rows[j].Cells[15].Value);
                        dataGridView1.Rows[j].Cells[17].Value = (Convert.ToDouble(dataGridView1.Rows[j].Cells[16].Value) / Convert.ToDouble(dataGridView1.Rows[j].Cells[13].Value)) * 1000;
                        if (dataGridView1.Rows[j].Cells[4].Value.ToString().Trim() == "FLAT")
                            dataGridView1.Rows[j].Cells[18].Value = (Convert.ToDouble(dataGridView1.Rows[j].Cells[17].Value) / Convert.ToDouble(dataGridView1.Rows[j].Cells[3].Value)) * 100;
                        else if (dataGridView1.Rows[j].Cells[4].Value.ToString().Trim() == "FLAT-GZT")
                            dataGridView1.Rows[j].Cells[18].Value = (Convert.ToDouble(dataGridView1.Rows[j].Cells[17].Value) / Convert.ToDouble(dataGridView1.Rows[j].Cells[3].Value)) * 100;
                        else
                            dataGridView1.Rows[j].Cells[18].Value = (Convert.ToDouble(dataGridView1.Rows[j].Cells[17].Value) / (Convert.ToDouble((dataGridView1.Rows[j].Cells[3].Value)) * 2)) * 100;
                        dataGridView1.Rows[j].Cells[17].Value = Math.Round(Convert.ToDouble(dataGridView1.Rows[j].Cells[17].Value), 2);
                        dataGridView1.Rows[j].Cells[18].Value = Math.Round(Convert.ToDouble(dataGridView1.Rows[j].Cells[18].Value), 2);
                        if (dataGridView1.Rows[j].Cells[19].FormattedValue.ToString().Trim() == "")
                        {
                            dataGridView1.Rows[j].Cells[19].Value = ".";
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("dataGridView1_CellContentClick :" + ex.Message);
            }
        }

        private void dataGridView1_DataError(object sender, DataGridViewDataErrorEventArgs e)
        {
            e.ThrowException = false;
        }

        private void dataGridView1_EditingControlShowing(object sender, DataGridViewEditingControlShowingEventArgs e)
        {
            if (e.Control is TextBox)
            {
                TextBox tb = e.Control as TextBox;
                tb.KeyPress += new KeyPressEventHandler(tb_KeyPress);
            }
        }
        void tb_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (this.dataGridView1.CurrentCell.ColumnIndex == 14 || this.dataGridView1.CurrentCell.ColumnIndex == 15)
            {
                if (!(char.IsDigit(e.KeyChar)))
                {
                    if (e.KeyChar != '\b' && e.KeyChar != '.') //allow the backspace key
                    {
                        e.Handled = true;
                    }
                }
            }
        }

        private void button1_Click(object sender, EventArgs e)
        {
            try
            {


                OpenFileDialog fDialog = new OpenFileDialog();

                fDialog.Title = "Open Excel File";
                fDialog.Filter = "Excel File|*.csv;*.xls;*.xlsx";
                if (fDialog.ShowDialog() == DialogResult.OK)
                {
                    // Get the data.
                    String path = fDialog.FileName;
                    string connString = "";
                    string strFileType = Path.GetExtension(fDialog.FileName.ToString()).ToLower();

                    DataTable dt = new DataTable();

                    if (strFileType.Trim() == ".csv")
                    {
                        string[,] values = ProductionCommonFunction.LoadCsv(path);
                        int num_rows = values.GetUpperBound(0) + 1;
                        int num_cols = values.GetUpperBound(1) + 1;
                        // Add the data.
                        for (int r = 1; r < num_rows; r++)
                        {
                            dataGridView1.Rows.Add();
                            for (int c = 0; c < num_cols; c++)
                            {

                                if (values[0, c] == dataGridView1.Columns[c].HeaderText)
                                    dataGridView1.Rows[r - 1].Cells[c].Value = values[r, c].ToString().Trim();
                                else
                                {
                                    for (int i = c; i < dataGridView1.Columns.Count; i++)
                                    {
                                        if (values[0, c] == dataGridView1.Columns[i].HeaderText)
                                        {
                                            if (values[0, c] == "IsCoated")
                                                dataGridView1.Rows[r - 1].Cells[i].Value = values[r, c].Trim().ToUpper();
                                            else
                                                dataGridView1.Rows[r - 1].Cells[i].Value = values[r, c];
                                            break;
                                        }
                                    }
                                }
                            }
                        }
                    }
                    else
                    {
                        dt = ProductionCommonFunction.GetCsvFileToDatatable(path, true, false, strFileType.Substring(1, strFileType.Length - 1));
                        if (dt.Rows.Count > 0)
                        {
                            int num_rows = dt.Rows.Count;
                            int num_cols = dt.Columns.Count;

                            for (int r = 0; r < num_rows; r++)
                            {
                                dataGridView1.Rows.Add();
                                for (int c = 0; c < num_cols; c++)
                                {
                                    if (dt.Rows[0][c] == dataGridView1.Columns[c].HeaderText)
                                        dataGridView1.Rows[r - 1].Cells[c].Value = dt.Rows[r][c].ToString().Trim();
                                    else
                                    {
                                        for (int i = c; i < dataGridView1.Columns.Count; i++)
                                        {
                                            if (dt.Columns[c].ToString() == dataGridView1.Columns[i].HeaderText)
                                            {
                                                string coluname = dt.Columns[c].ToString();

                                                if (coluname == "IsCoated")
                                                    dataGridView1.Rows[r].Cells[i].Value = dt.Rows[r][c].ToString().Trim().ToUpper();
                                                else
                                                    dataGridView1.Rows[r].Cells[i].Value = dt.Rows[r][c];
                                                break;
                                            }
                                        }
                                    }
                                }
                                dataGridView1.Rows[r].Cells[16].Value = Utility.SafeConvertToDouble(dataGridView1.Rows[r].Cells[14].Value) - Utility.SafeConvertToDouble(dataGridView1.Rows[r].Cells[15].Value);
                                dataGridView1.Rows[r].Cells[17].Value = (Utility.SafeConvertToDouble(dataGridView1.Rows[r].Cells[16].Value) / Utility.SafeConvertToDouble(dataGridView1.Rows[r].Cells[13].Value)) * 1000;
                                if (dataGridView1.Rows[r].Cells[4].Value.ToString().Trim() == "FLAT")
                                    dataGridView1.Rows[r].Cells[18].Value = (Utility.SafeConvertToDouble(dataGridView1.Rows[r].Cells[17].Value) / Utility.SafeConvertToDouble(dataGridView1.Rows[r].Cells[3].Value)) * 100;
                                else if (dataGridView1.Rows[r].Cells[4].Value.ToString().Trim() == "FLAT-GZT")
                                    dataGridView1.Rows[r].Cells[18].Value = (Utility.SafeConvertToDouble(dataGridView1.Rows[r].Cells[17].Value) / Utility.SafeConvertToDouble(dataGridView1.Rows[r].Cells[3].Value)) * 100;
                                else
                                    dataGridView1.Rows[r].Cells[18].Value = (Utility.SafeConvertToDouble(dataGridView1.Rows[r].Cells[17].Value) / (Utility.SafeConvertToDouble((dataGridView1.Rows[r].Cells[3].Value)) * 2)) * 100;
                                dataGridView1.Rows[r].Cells[17].Value = Math.Round(Utility.SafeConvertToDouble(dataGridView1.Rows[r].Cells[17].Value), 2);
                                dataGridView1.Rows[r].Cells[18].Value = Math.Round(Utility.SafeConvertToDouble (dataGridView1.Rows[r].Cells[18].Value), 2);
                                if (dataGridView1.Rows[r].Cells[19].FormattedValue.ToString().Trim() == "")
                                {
                                    dataGridView1.Rows[r].Cells[19].Value = ".";
                                }
                                if (dataGridView1.Rows[r].Cells[0].FormattedValue.ToString().Trim() != ""
                                      && dataGridView1.Rows[r].Cells[1].FormattedValue.ToString().Trim() != "" &&
                                       dataGridView1.Rows[r].Cells[3].FormattedValue.ToString().Trim() != "" &&
                                       dataGridView1.Rows[r].Cells[4].FormattedValue.ToString().Trim() != "" &&
                                       dataGridView1.Rows[r].Cells[6].FormattedValue.ToString().Trim() != "")
                                {

                                    dataGridView1.Rows[r].Cells[11].Value = dataGridView1.Rows[r].Cells[0].Value + " " +
                                        dataGridView1.Rows[r].Cells[3].Value + " " + dataGridView1.Rows[r].Cells[4].Value + " " +
                                        dataGridView1.Rows[r].Cells[6].Value;
                                }
                                 
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        // till here 



        //private void button1_Click(object sender, EventArgs e)
        //{
        //    OpenFileDialog fDialog = new OpenFileDialog();

        //    fDialog.Title = "Open Excel File";
        //    fDialog.Filter = "CSV File|*.csv";

        //    if (fDialog.ShowDialog() == DialogResult.OK)
        //    {
        //        dataGridView1.Rows.Clear();

        //        String path = fDialog.FileName;
        //        string connString = "";
        //        string strFileType = Path.GetExtension(fDialog.FileName.ToString()).ToLower();

        //        DataTable dt = new DataTable();

        //        if (strFileType.Trim() == ".csv")
        //        {
        //            dt = ProductionCommonFunction.GetCsvFileToDatatable(path, true);
        //        }

        //        if (dt.Rows.Count > 0)
        //        {
        //            for (int i = 0; i < dt.Rows.Count; i++)
        //            {
        //                dataGridView1.Rows.Add
        //                    (
        //                     dt.Rows[i]["Material"],
        //                   Convert.ToString(dt.Rows[i]["Party Roll No"]),
        //                     "",
        //                     dt.Rows[i]["Size(cm)"],
        //                     dt.Rows[i]["Type"],
        //                     dt.Rows[i]["ReqGSM"],
        //                     dt.Rows[i]["Colour"],
        //                     dt.Rows[i]["Sector"],
        //                     dt.Rows[i]["Mesh"],
        //                     dt.Rows[i]["PartyName"],
        //                     dt.Rows[i]["MarketingInvNo"],
        //                     "" + dt.Rows[i]["Material"] + " " + dt.Rows[i]["Size(cm)"] + " " + dt.Rows[i]["Type"] + " " + dt.Rows[i]["Colour"] + "",
        //                     dt.Rows[i]["IsCoated"],
        //                     dt.Rows[i]["Metre"],
        //                     dt.Rows[i]["GrossWt"],
        //                     dt.Rows[i]["TareWt"],
        //                     "",
        //                     "",
        //                     "",
        //                     dt.Rows[i]["Remarks"]
        //                    );
        //            }
        //        }
        //    }
        //}

        //private void ddlBuyerName_SelectedIndexChanged(object sender, EventArgs e)
        //{

        //}

        private void label7_Click(object sender, EventArgs e)
        {
            DataTable dt = new DataTable();

            // add column from dg

            foreach (DataGridViewColumn c in dataGridView1.Columns)
            {
                if (c.HeaderText.ToLower() != "netwt" && c.HeaderText.ToLower() != "actualgpm" && c.HeaderText.ToLower() != "actualgsm" && c.HeaderText.ToLower() != "roll no")
                    dt.Columns.Add(c.HeaderText);
            }

            Export.ToFile(dt);
        }

        private void label6_Click(object sender, EventArgs e)
        {

        }

        private void comboCompanyName_SelectedIndexChanged(object sender, EventArgs e)
        {
            try
            {
                mmCommonFunction.LoadVendorUnlock(comboPartyName, comboCompanyName.Text, dateLoomEntry.Value, false);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private void comboPartyName_SelectedIndexChanged(object sender, EventArgs e)
        {

            textInvno.Text = "";
            textInvno.Enabled = false;
            comboMRNNo.Enabled = true;
            chkInvoiceList.Items.Clear();
            chkInvoiceList.Text = "";
        }

        private void comboMRNNo_SelectedIndexChanged(object sender, EventArgs e)
        {
            try
            {
                textInvno.DataSource = null;
                textInvno.Text = "";
                textInvno.Enabled = false;
                txtMRNQty.Text = "";
                if (comboMRNNo.Text == "MRN")
                {
                    textInvno.Enabled = true;
                    string strsql = "select distinct MRNo,SrNo,partyname,ItemCode,Unit ,sum(AcceptedQty) as Qty from Vw_StoreInwards V where CompanyName='"
                        + comboCompanyName.Text + "' and PartyName='" + comboPartyName.Text
                        + "' and V.MISCATEGORY='SF' and (itemname not like '%cutpc%' ) and V.misgrupitem like '%fabric%' " +
                        " and    NOT EXISTS ( select StoreInwardNo from MISOutsideRollEntry WHERE V.SrNo=MISOutsideRollEntry.StoreInwardNo AND FGItemCode=V.ITEMCODE) " +
                        " AND ISNULL(Cancel,'')='' group by MRNo,SrNo,partyname,Unit,ItemCode order by Srno";
                    using (System.Data.SqlClient.SqlConnection conn = new System.Data.SqlClient.SqlConnection(Utility.MaterialConnectionString))
                    {
                        //textInvno.Items.Clear();
                        conn.Open();
                        System.Data.SqlClient.SqlDataAdapter Adapter = new System.Data.SqlClient.SqlDataAdapter();
                        Adapter.SelectCommand = new System.Data.SqlClient.SqlCommand(strsql, conn);
                        DataTable dtMRN = new DataTable();
                        Adapter.Fill(dtMRN);
                        textInvno.DataSource = null;
                        textInvno.DataSource = dtMRN;
                        textInvno.DisplayMember = "MRNo";
                        textInvno.ValueMember = "SrNo";

                    }
                }
                else if (comboMRNNo.Text == "FIBC WIP")
                {
                    string strsql = "select isnull(StkInHand,0) as StkInHand from warehouse V where CompanyName='"
                        + comboCompanyName.Text + "' and WareHouseName='FIBC Bag Godown' and ItemName='" + comboMRNNo.Text + "'";
                    using (System.Data.SqlClient.SqlConnection conn = new System.Data.SqlClient.SqlConnection(Utility.MaterialConnectionString))
                    {
                        //textInvno.Items.Clear();
                        conn.Open();
                        System.Data.SqlClient.SqlDataAdapter Adapter = new System.Data.SqlClient.SqlDataAdapter();
                        Adapter.SelectCommand = new System.Data.SqlClient.SqlCommand(strsql, conn);
                        DataTable dtMRN = new DataTable();
                        Adapter.Fill(dtMRN);
                        if (dtMRN.Rows.Count > 0)
                        {
                            txtMRNQty.Text = Utility.SafeConvertToDouble(dtMRN.Rows[0][0]).ToString();
                        }
                    }
                }
                else if (comboMRNNo.Text == "Small Bags WIP")
                {
                    string strsql = "select isnull(StkInHand,0) as StkInHand from warehouse V where CompanyName='"
                        + comboCompanyName.Text + "' and WareHouseName='Small Bag Godown' and ItemName='" + comboMRNNo.Text + "'";
                    using (System.Data.SqlClient.SqlConnection conn = new System.Data.SqlClient.SqlConnection(Utility.MaterialConnectionString))
                    {
                        //textInvno.Items.Clear();
                        conn.Open();
                        System.Data.SqlClient.SqlDataAdapter Adapter = new System.Data.SqlClient.SqlDataAdapter();
                        Adapter.SelectCommand = new System.Data.SqlClient.SqlCommand(strsql, conn);
                        DataTable dtMRN = new DataTable();
                        Adapter.Fill(dtMRN);
                        if (dtMRN.Rows.Count > 0)
                        {
                            txtMRNQty.Text = Utility.SafeConvertToDouble(dtMRN.Rows[0][0]).ToString();
                        }
                    }
                }

            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private void textInvno_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (textInvno.SelectedValue == "System.Data.DataRowView")
                return;

            textInvno.Enabled = true;
            comboItem.Text = "";
            comboItem.DataSource = null;
            comboItem.Enabled = true;
            string strsql = "select distinct ItemCode,ItemName from Vw_StoreInwards V where CompanyName='"
                + comboCompanyName.Text + "' and PartyName='" + comboPartyName.Text + "' and srno='" + textInvno.SelectedValue + "' and " +
                " V.MISCATEGORY='SF' and (itemname not like '%cutpc%' ) and V.misgrupitem like '%fabric%' group by ItemCode,ItemName";
            using (System.Data.SqlClient.SqlConnection conn = new System.Data.SqlClient.SqlConnection(Utility.MaterialConnectionString))
            {
                //textInvno.Items.Clear();
                conn.Open();
                System.Data.SqlClient.SqlDataAdapter Adapter = new System.Data.SqlClient.SqlDataAdapter();
                Adapter.SelectCommand = new System.Data.SqlClient.SqlCommand(strsql, conn);
                DataTable dtItem = new DataTable();
                Adapter.Fill(dtItem);
                comboItem.DataSource = null;
                comboItem.DataSource = dtItem;
                comboItem.DisplayMember = "itemName";
                comboItem.ValueMember = "ItemCode";
            }


            //strsql = "select distinct MRNo,SrNo,partyname,ItemCode,Unit ,sum(AcceptedQty) as Qty from Vw_StoreInwards V where CompanyName='"
            //    + comboCompanyName.Text + "' and PartyName='" + comboPartyName.Text + "' and srno='" + textInvno.SelectedValue + "' and " +
            //    " V.MISCATEGORY='SF' and (itemname not like '%cutpc%' ) and V.misgrupitem like '%fabric%' group by MRNo,SrNo,partyname,Unit,ItemCode order by Srno";
            //using (System.Data.SqlClient.SqlConnection conn = new System.Data.SqlClient.SqlConnection(Utility.MaterialConnectionString))
            //{
            //    //textInvno.Items.Clear();
            //    conn.Open();
            //    System.Data.SqlClient.SqlCommand cmd = new System.Data.SqlClient.SqlCommand(strsql, conn);
            //    System.Data.SqlClient.SqlDataReader reader = cmd.ExecuteReader();
            //    if (reader.Read())
            //    {
            //        txtMRNQty.Text = Math.Round(Utility.SafeConvertToDouble(reader["Qty"]), FrmMain.ERPQtyDigit).ToString();
            //    }
            //    reader.Close();
            //}
        }

        private void textInvno_Leave(object sender, EventArgs e)
        {

        }

        private void dataGridView1_CurrentCellDirtyStateChanged(object sender, EventArgs e)
        {
            try
            {
                string material = "";
                material = Convert.ToString(dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[dtMaterial.Index].Value);
                DataGridViewComboBoxCell Col11 = (DataGridViewComboBoxCell)dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[ColFGCode.Index];
                if (dtIsCoated.Index == dataGridView1.CurrentCell.ColumnIndex)
                {
                    string strCoated = Convert.ToString(dataGridView1.Rows[dataGridView1.CurrentCell.RowIndex].Cells[dtIsCoated.Index].Value);
                    if (strCoated.ToLower() == "yes")
                    {
                        if (material.ToLower() == "pp" || material.ToLower() == "rp")
                        {
                            Col11.DataSource = Database.GetDataTable("select distinct itemcode,ItemName from item  where (GroupName like '%Fabric%' ) and MISCATEGORY='SF' and  (misgrupitem like '%lam%fabric%') and " +
                                " (itemname not like '%cutpc%'  )  AND (ITEMNAME LIKE '" + material + "%') and todate is null and CompanyName='" + comboCompanyName.Text + "'");
                            Col11.DisplayMember = "ItemName";
                            Col11.ValueMember = "ItemCode";
                        }
                        else if (material.ToLower() == "liner")
                        {
                            Col11.DataSource = Database.GetDataTable("select distinct itemcode,ItemName from item  where misgrupitem in ('PE Film','LDPE/LLDPE Film') and " +
                                "  todate is null and CompanyName='" + comboCompanyName.Text + "'");
                            Col11.DisplayMember = "ItemName";
                            Col11.ValueMember = "ItemCode";
                        }
                        else
                        {
                            Col11.DataSource = Database.GetDataTable("select distinct itemcode,ItemName from item  where (GroupName like '%Fabric%' ) and MISCATEGORY='SF' and  (misgrupitem like '%lam%fabric%') and " +
                                " (itemname not like '%cutpc%'  )  AND (ITEMNAME LIKE '" + material + "%') and todate is null and CompanyName='" + comboCompanyName.Text + "'");
                            Col11.DisplayMember = "ItemName";
                            Col11.ValueMember = "ItemCode";
                        }
                    }
                    else
                    {
                        if (material.ToLower() == "liner")
                        {
                            Col11.DataSource = Database.GetDataTable("select distinct itemcode,ItemName from item  where   misgrupitem in ('PE Film','LDPE/LLDPE Film') and " +
                                "  todate is null and CompanyName='" + comboCompanyName.Text + "'");
                            Col11.DisplayMember = "ItemName";
                            Col11.ValueMember = "ItemCode";
                        }
                        else
                        {
                            Col11.DataSource = Database.GetDataTable("select distinct itemcode,ItemName from item  where (((GroupName like '%Fabric%' ) and MISCATEGORY='SF' and  misgrupitem like '%ul%fabric%' and " +
                                " (itemname not like '%cutpc%'  )) ) AND (ITEMNAME LIKE '" + material + "%') and todate is null and CompanyName='" + comboCompanyName.Text + "'");
                            Col11.DisplayMember = "ItemName";
                            Col11.ValueMember = "ItemCode";
                        }
                    }
                }
                else if (dtMaterial.Index == dataGridView1.CurrentCell.ColumnIndex)
                {
                    if (material.ToLower() == "liner")
                    {
                        Col11.DataSource = Database.GetDataTable("select distinct itemcode,ItemName from item  where   misgrupitem in ('PE Film','LDPE/LLDPE Film') and " +
                            "  todate is null and CompanyName='" + comboCompanyName.Text + "'");
                        Col11.DisplayMember = "ItemName";
                        Col11.ValueMember = "ItemCode";
                    }
                    else
                    {
                        Col11.DataSource = Database.GetDataTable("select distinct itemcode,ItemName from item  where (((GroupName like '%Fabric%' ) and MISCATEGORY='SF' and  misgrupitem like '%ul%fabric%' and " +
                            " (itemname not like '%cutpc%'  )) ) AND (ITEMNAME LIKE '" + material + "%') and todate is null and CompanyName='" + comboCompanyName.Text + "'");
                        Col11.DisplayMember = "ItemName";
                        Col11.ValueMember = "ItemCode";
                    }
                }
            }

            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }


        }

        private void comboItem_SelectedIndexChanged(object sender, EventArgs e)
        {
            string strsql = "select distinct MRNo,SrNo,partyname,ItemCode,Unit ,sum(AcceptedQty) as Qty from Vw_StoreInwards V where CompanyName='"
                 + comboCompanyName.Text + "' and PartyName='" + comboPartyName.Text + "' and srno='" + textInvno.SelectedValue + "' and " +
                 " itemcode='" + comboItem.SelectedValue + "' group by MRNo,SrNo,partyname,Unit,ItemCode order by Srno";
            using (System.Data.SqlClient.SqlConnection conn = new System.Data.SqlClient.SqlConnection(Utility.MaterialConnectionString))
            {
                //textInvno.Items.Clear();
                conn.Open();
                System.Data.SqlClient.SqlCommand cmd = new System.Data.SqlClient.SqlCommand(strsql, conn);
                System.Data.SqlClient.SqlDataReader reader = cmd.ExecuteReader();
                if (reader.Read())
                {
                    txtMRNQty.Text = Math.Round(Utility.SafeConvertToDouble(reader["Qty"]), FrmMain.ERPQtyDigit).ToString();
                }
                reader.Close();
            }
        }

        private void button2_Click(object sender, EventArgs e)
        {
            if (Database.OpenConnection(Utility.MaterialConnectionString))
            {

                dtRollDtl = new DataTable();

                dtRollDtl = Database.GetDataTable("select *   from vw_Prod_OutsideRollInternal where ReceivingCompany='" + comboCompanyName.Text + "' and sysdate between '" +
                    AccountCommonFunction.FinancialYearStart().ToString("yyyy-MM-dd 00:00:00") + "' and '"
                    + dateLoomEntry.Value.ToString("yyyy-MM-dd 23:59:59") + "' and LoomType='Loom' and PartyName in (" +
                    "select name from factoryinfo where SrNo in (select InternalVendor.actualCompanyId from InternalVendor where FirmName ='" +
                    comboPartyName.Text + "'))");// and vw_Prod_OutsideRollInternal.Invno not in ( select invno from MISOutsideRollEntry)");



                DataTable dtFirmName = dtRollDtl.Copy();

                DataTable temp = dtFirmName.DefaultView.ToTable(true, "Invno");

                chkInvoiceList.Items.Clear();
                chkInvoiceList.Text = "";
                for (int i = 0; i <= temp.Rows.Count - 1; i++)
                {
                    chkInvoiceList.Items.Add(temp.Rows[i]["InvNo"].ToString());
                }

            }
        }

        private void chkInvoiceList_Leave(object sender, EventArgs e)
        {

        }

        private void button3_Click(object sender, EventArgs e)
        {
            try
            {
                if (chkInvoiceList.CheckedItems.Count == 0)
                    return;
                DataTable dtTemp = dtRollDtl.Copy();
                DataTable dtload = new DataTable();
                dataGridView1.Rows.Clear();
                for (int P = 0; P <= chkInvoiceList.CheckedItems.Count - 1; P++)
                {
                    #region load Selected Inv
                    string Invno = chkInvoiceList.CheckedItems[P].ToString();
                    dtTemp.DefaultView.RowFilter = "ReceivingCompany='" + comboCompanyName.Text + "' and invNo='" + Invno + "' and FGItemCode='" + comboItem.SelectedValue + "'";
                    dtTemp.DefaultView.Sort = "invNo asc";
                    if (dtTemp.DefaultView.ToTable().Rows.Count == 0)
                    {
                        continue;
                    }
                    dtload.Merge(dtTemp.DefaultView.ToTable().Copy());
                    #endregion
                }
                if (dtload.Rows.Count == 0)
                {
                    dataGridView1.Rows.Clear();
                    throw new ERPErrorException("No data found");
                }
                dtload.DefaultView.Sort = "invNo asc";
                DataTable dt = new DataTable();

                dt = dtload.DefaultView.ToTable(true, "Material", "Despatch RollNo", "LamRollNo", "PartyROllNo", "RollNo", "Size", "Type", "reqGsm", "Color", "Sector", "Mesh", "Quality", "IsCoated", "Meter", "GrossWT", "TareWt", "NetWt", "ActualGpM", "ActualGSM", "sysdate", "Remarks", "TransId", "ForPartyName", "PONO", "LoomType", "FGItemCode", "InvNo").Copy();
                for (int i = 0; i <= dt.Rows.Count - 1; i++)
                {

                    string Material = dt.Rows[i]["Material"].ToString();
                    string DespatchRollNo = dt.Rows[i]["Despatch RollNo"].ToString();
                    string LamRollNo = dt.Rows[i]["LamRollNo"].ToString();
                    string PartyROllNo = dt.Rows[i]["PartyROllNo"].ToString();
                    string RollNo = dt.Rows[i]["RollNo"].ToString();
                    string Size = dt.Rows[i]["Size"].ToString();
                    string Type = dt.Rows[i]["Type"].ToString();
                    string reqGsm = dt.Rows[i]["reqGsm"].ToString();
                    string Color = dt.Rows[i]["Color"].ToString();
                    string Sector = dt.Rows[i]["Sector"].ToString();
                    string Mesh = dt.Rows[i]["Mesh"].ToString();
                    string Quality = dt.Rows[i]["Quality"].ToString();
                    string IsCoated = dt.Rows[i]["IsCoated"].ToString();
                    string Meter = dt.Rows[i]["Meter"].ToString();
                    string GrossWT = dt.Rows[i]["GrossWT"].ToString();
                    string TareWt = dt.Rows[i]["TareWt"].ToString();
                    string NetWt = dt.Rows[i]["NetWt"].ToString();
                    string ActualGpM = dt.Rows[i]["ActualGpM"].ToString();
                    string ActualGSM = dt.Rows[i]["ActualGSM"].ToString();
                    string sysdate = dt.Rows[i]["sysdate"].ToString();
                    string Remarks = dt.Rows[i]["Remarks"].ToString();
                    string TransId = dt.Rows[i]["TransId"].ToString();
                    string ForPartyName = dt.Rows[i]["ForPartyName"].ToString();
                    string PONO = dt.Rows[i]["PONO"].ToString();
                    string LoomType = dt.Rows[i]["LoomType"].ToString();
                    string FGItemCode = dt.Rows[i]["FGItemCode"].ToString();
                    string InvNo = dt.Rows[i]["InvNo"].ToString();
                    string[] substring;

                    if (Size.Length == 0 || Type.Length == 0 || Color.Length == 0)
                    {
                        string value = Quality;
                        //value = value.Replace("/", "");
                        substring = value.Split(' ');
                        Color = "";
                        Type = "";
                        Size = Convert.ToString(substring[1]);
                        if (substring.Length > 1)
                            Type = substring[2];

                        if (substring.Length >= 6)
                            Color = substring[3] + " " + substring[4] + " " + substring[5];
                        else if (substring.Length >= 5)
                            Color = substring[3] + " " + substring[4];
                        else if (substring.Length >= 4)
                            Color = substring[3];//+ " " + substring[4];                            
                        else if (substring.Length >= 2)
                            Color = substring[3];
                    }
                    dataGridView1.Rows.Add(Material, DespatchRollNo, "", Size, Type, reqGsm, Color, Sector, Mesh, ForPartyName, PONO, Quality, IsCoated,
                        Meter, GrossWT, TareWt, NetWt, ActualGpM, ActualGSM, PartyROllNo, "", "", FGItemCode, TransId, InvNo);
                }
                getrollno();

            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }


    }
}
