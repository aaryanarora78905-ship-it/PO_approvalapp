import { loadingWalkStep } from "@/lib/test-walk-bus";

export const WALK_COMPANY = "ZZ TEST WOVEN PVT LTD";

/** Last day of the dated run. Null means today, used before a purchase pins the run. */
let walkBaseDate: string | null = null;

export function setWalkBaseDate(iso: string | null) {
  walkBaseDate = iso && /^\d{4}-\d{2}-\d{2}$/.test(iso) ? iso : null;
}

function walkBase() {
  if (!walkBaseDate) return new Date();
  const [year, month, day] = walkBaseDate.split("-").map(Number);
  return new Date(year, month - 1, day);
}

/** Local yyyy-mm-dd, the dated-run day plus `offset` days. */
export function walkDate(offset = 0) {
  const d = walkBase();
  d.setDate(d.getDate() + offset);
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
}

export type WalkStep = {
  id: number;
  kind: "entry" | "check" | "refuse";
  title: string;
  route: string;
  /** Server proof. Entry steps. Check and refuse steps use the confirm button. */
  proof?: string;
  do: string[];
  check: string[];
  /** Days from today for the document date. Old walk leaves this empty, which means today. */
  dateOffset?: number;
  fromOffset?: number;
  toOffset?: number;
  reportType?: 0 | 1 | 2;
  tab?: "tape" | "loom";
  sourceOffset?: number;
};

export const WALK_STEPS: WalkStep[] = [
  { id: 1, kind: "entry", proof: "purchase", title: "Purchase P1", route: "/stock/mrn/without-po",
    do: ["Store Inwards without PO. Party ZZ Test Supplier. Bill P1, challan P1, today's date.", "Raw Material: PP 10,000 rate 100, Filler 5,000 rate 30, LDPE 10,000 rate 150, LLDPE 10,000 rate 110, UV 10,000 rate 200.", "Roll Material: PP UL Fabric 1,000 rate 130, as rolls P1-1, P1-2, P1-3, P1-4 of 250 kg."],
    check: ["Save. The stock-report step is next."] },
  { id: 2, kind: "check", title: "Check purchases", route: "/stock/analysis",
    do: ["Open Stock analysis for ZZ TEST WOVEN PVT LTD, today's date."],
    check: ["PP 10,000, Filler 5,000, LDPE 10,000, LLDPE 10,000, UV 10,000 on Raw Material.", "Fabric 1,000 on Roll Material, four rolls of 250 kg. Openings 0."] },
  { id: 3, kind: "entry", proof: "jobin", title: "Job In Others J1", route: "/stock/mrn/without-po",
    do: ["Same screen. Category Job In, sub-category Other. Challan J1, today's date, party ZZ Test Supplier.", "PP 2,000 and LDPE 200 onto Raw Material Godown."],
    check: ["Save."] },
  { id: 4, kind: "check", title: "Check job-in", route: "/stock/analysis",
    do: ["Refresh the stock report."],
    check: ["Factory owned closing stays PP 10,000 and LDPE 10,000. LLDPE 10,000.", "The Job In Others 2,000 PP and 200 LDPE are only in Recd For JW (Others) and Cl.Factory JW (Others)."] },
  { id: 5, kind: "entry", proof: "challan", title: "Challan 5A", route: "/invoice/challan",
    do: ["ZZT-JW-1. Job worker ZZ Test Supplier. Godown Raw Material. Nature Job work. Today's date.", "PP 1,000 sub code 1. UV 200 sub code 2."],
    check: ["Save. UV is 200, not 1,000."] },
  { id: 6, kind: "check", title: "Check job send", route: "/stock/analysis",
    do: ["Refresh the stock report."],
    check: ["PP factory owned 9,000. The 2,000 Job In Others stays in Cl.Factory JW (Others). Sent 1,000.", "UV 9,800, sent 200."] },
  { id: 7, kind: "entry", proof: "tape", title: "Tape plant onto Bobbin", route: "/plant-reports",
    do: ["Tape tab, today. From Raw Material Godown, to Bobbin Godown.", "Consume PP 6,800, Filler 190, UV 60. Wastage 50. Product PP Tapes 7,000."],
    check: ["Save. Tapes must land on Bobbin, not Loom."] },
  { id: 8, kind: "check", title: "Check Bobbin", route: "/stock/analysis",
    do: ["Refresh the stock report."],
    check: ["PP Tapes 7,000 on Bobbin Godown. Wastage 50 is Total Production, not a stock adjustment. Filler 4,810, UV 9,740.", "PP factory owned 2,200. The 2,000 Job In Others stays in Cl.Factory JW (Others)."] },
  { id: 9, kind: "entry", proof: "bobbinMove", title: "Bobbin to Loom", route: "/stock/warehouse-item-transfer",
    do: ["Raw material transfer. PP Tapes 7,000 from Bobbin Godown to Loom Godown. Today's date."],
    check: ["Save."] },
  { id: 10, kind: "check", title: "Check tapes on Loom", route: "/stock/analysis",
    do: ["Refresh the stock report."],
    check: ["Bobbin 0. PP Tapes 0, with Warehouse Transfer Out 7,000. Loom WIP 7,000 on Loom Godown, with Warehouse Transfer In 7,000."] },
  { id: 11, kind: "entry", proof: "loom", title: "Loom rolls", route: "/plant-reports",
    do: ["Loom tab, today, shift A, loom 1.", "Twenty rolls of 250 kg, metre 1,000, gross 255, tare 5.", "Wastage 100 kg in the wastage field, not as a roll. Loom WIP consumed is 5,100 kg."],
    check: ["Save. The twenty rolls go straight to Roll Material Godown. The 100 kg goes to Wastage Godown."] },
  { id: 12, kind: "check", title: "Check loom", route: "/stock/analysis",
    do: ["Refresh the stock report."],
    check: ["Loom WIP left on Loom 1,900. Fabric production 5,000. Wastage production 100.", "No Br Transfer Sent or Warehouse Inwards for the loom rolls."] },
  { id: 13, kind: "check", title: "Loom wastage", route: "/stock/analysis",
    do: ["Open the PP/HD Wastage/Scrap detail."],
    check: ["The 100 kg loom wastage is on Wastage Godown. There is no fabric waste roll to move."] },
  { id: 14, kind: "check", title: "Rolls on Roll Material", route: "/stock/warehouse-transfer",
    do: ["Roll transfer, from Loom Godown."],
    check: ["No loom rolls are waiting. The save already put all twenty on Roll Material Godown."] },
  { id: 15, kind: "check", title: "Check Roll Material", route: "/stock/analysis",
    do: ["Refresh the stock report and open the fabric detail."],
    check: ["Twenty 250 kg rolls are on Roll Material with the purchased 1,000."] },
  { id: 16, kind: "entry", proof: "lamMove", title: "Rolls to Lamination", route: "/stock/warehouse-transfer",
    do: ["Roll transfer. ZZT-L-I26L-00005 and ZZT-L-I26L-00006, Roll Material Godown to Lamination Godown. Type Loom. Today's date."],
    check: ["Save both rolls. Lamination entry only lists rolls already in Lamination Godown."] },
  { id: 17, kind: "entry", proof: "lamRolls", title: "Lamination rolls", route: "/stock/lamination",
    do: ["Laminate ZZT-L-I26L-00005 at gross 317, tare 4, net 313. Laminate ZZT-L-I26L-00006 at gross 316, tare 4, net 312.", "On the same screen: PP 100 and LDPE 50 from Raw Material, wastage 25. Coating is 125, so material 150 = 125 + 25."],
    check: ["Save once. Rolls, material and wastage post together."] },
  { id: 18, kind: "check", title: "Lamination consumption", route: "/plant-reports",
    do: ["Tape plant tab, plant Lamination, today."],
    check: ["Nothing to enter. Saving a new Lamination consumption is refused, because the lamination save already took PP 100 and LDPE 50."] },
  { id: 19, kind: "check", title: "Check coating", route: "/stock/analysis",
    do: ["Refresh the stock report."],
    check: ["PP factory owned 2,100. LDPE factory owned 9,950. Wastage 175. LLDPE still 10,000.", "The Job In Others 2,000 PP and 200 LDPE stay out of factory owned. Sent PP is already 1,000."] },
  { id: 20, kind: "check", title: "Check laminated fabric", route: "/stock/analysis",
    do: ["Refresh the stock report."],
    check: ["Those two 250 kg rolls are gone from fabric. Laminated fabric 625 on Lamination Godown."] },
  { id: 21, kind: "entry", proof: "needle", title: "Needle rolls", route: "/stock/needle",
    do: ["Today. Two webbing rolls: 300 and 200. Wastage 20 kg in the wastage field.", "The save consumes 520 kg of Loom WIP from Loom Godown. Cards land on Roll Material. The 20 kg goes to Wastage Godown."],
    check: ["Save. No separate Needle Loom consumption entry."] },
  { id: 22, kind: "check", title: "Needle consumption record", route: "/plant-reports",
    do: ["Tape plant tab, plant Needle Loom, today."],
    check: ["Nothing to enter. Saving a new Needle Loom consumption is refused, because the needle save already took the 520 kg of tapes."] },
  { id: 23, kind: "check", title: "Check webbing and tapes", route: "/stock/analysis",
    do: ["Refresh the stock report."],
    check: ["Loom WIP 1,380 on Loom Godown. Webbing 500 on Roll Material."] },
  { id: 24, kind: "check", title: "Webbing wastage", route: "/stock/analysis",
    do: ["Open the PP/HD Wastage/Scrap detail."],
    check: ["Wastage Godown has the 20 kg needle wastage. There is no webbing waste roll to move."] },
  { id: 25, kind: "entry", proof: "fibcMove", title: "Fabric rolls to FIBC", route: "/stock/warehouse-transfer",
    do: ["Roll transfer. Fabric rolls ZZT-L-I26L-00001 to 00004, Roll Material Godown to FIBC Bag Godown. Type Loom. Today's date."],
    check: ["Save all four. That is 1,000 kg of fabric."] },
  { id: 26, kind: "entry", proof: "lamFibc", title: "Laminated roll to FIBC", route: "/stock/warehouse-transfer",
    do: ["Roll transfer. Laminated roll ZZT-L-I26L-00005L, Lamination Godown to FIBC Bag Godown. Type Loom. Today's date.", "The roll is 313 kg. Laminated fabric left on Lamination Godown is 312."],
    check: ["Save."] },
  { id: 27, kind: "entry", proof: "webFibc", title: "Webbing to FIBC", route: "/stock/warehouse-transfer",
    do: ["Roll transfer. The 200 kg webbing roll, type Needle Loom, Roll Material Godown to FIBC Bag Godown. Today's date."],
    check: ["Save. FIBC WIP becomes 1,513."] },
  { id: 28, kind: "check", title: "Check before bail", route: "/stock/analysis",
    do: ["Refresh the stock report."],
    check: ["Fabric book 4,500. Laminated 312. Webbing 300. FIBC WIP 1,513. Wastage 195. Loom WIP 1,380."] },
  { id: 29, kind: "entry", proof: "gate", title: "Bail gate", route: "/stock/fibc-bailing",
    do: ["Prepare yesterday's gate: FIBC wastage consumption 0 and the FIBC team row. Marketing order ZZ-MKT-1 quantity 20.", "Use Prepare gate. It does not move stock."],
    check: ["Today's bail can then save."] },
  { id: 30, kind: "entry", proof: "bail", title: "FIBC bail", route: "/stock/fibc-bailing",
    do: ["Two bails, today, shift A: ZZT-BAIL-01 10 pieces 500 kg, and ZZT-BAIL-02 10 pieces 500 kg.", "Party ZZ Test Buyer, buyer order ZZ-BO-1, marketing ZZ-MKT-1.", "Wastage 100 kg, once for the post. The bails take 1,000 kg of FIBC WIP and wastage takes another 100 kg, so 1,100 kg leaves FIBC WIP."],
    check: ["Post bailing. Bags 1,000 in two bails. Wastage Godown receives 100."] },
  { id: 31, kind: "check", title: "Check bags", route: "/stock/analysis",
    do: ["Refresh the stock report."],
    check: ["FIBC bags 1,000. FIBC WIP 413. Wastage 295."] },
  { id: 32, kind: "entry", proof: "despatchFabric", title: "Fabric to Despatch", route: "/stock/warehouse-transfer",
    do: ["P1-1 through P1-4, Roll Material to Despatch. Party ZZ Test Buyer, purpose Sales, type UnLaminated."],
    check: ["Save. Note the packing list number."] },
  { id: 33, kind: "entry", proof: "invFabric", title: "Fabric invoice", route: "/domestic-invoice",
    do: ["Domestic invoice. Fabric 1,000 kg, rate 200, department SF, LR-1, buyer order ZZ-BO-1, terms 30 days.", "Select the packing list from the Despatch transfer. Amount 236,000."],
    check: ["Save."] },
  { id: 34, kind: "check", title: "Check fabric sale", route: "/stock/analysis",
    do: ["Refresh the stock report and open the fabric detail."],
    check: ["Fabric sales 1,000. Book 3,500, in the fourteen remaining 250 kg rolls."] },
  { id: 35, kind: "entry", proof: "fibcDespatch", title: "FIBC despatch", route: "/invoice/fibc",
    do: ["Company ZZ TEST WOVEN PVT LTD, today's date. Pick party ZZ Test Buyer. Invoice no ZZT-FIBC-1.", "Tick only bail ZZT-BAIL-01: 10 pcs, 500 kg. Bails go whole, as in the desktop form. The packing list number is generated on save."],
    check: ["Save. Note the packing list number. ZZT-BAIL-01 leaves the list. ZZT-BAIL-02 stays waiting."] },
  { id: 36, kind: "entry", proof: "invBags", title: "Bag invoice", route: "/domestic-invoice",
    do: ["Bags 500 kg, rate 150, department FG, LR-2, buyer order ZZ-BO-1, terms 30 days.", "Select the FIBC packing list. Amount 88,500."],
    check: ["Save."] },
  { id: 37, kind: "check", title: "Check bag sale", route: "/stock/analysis",
    do: ["Refresh the stock report."],
    check: ["Bag sales 500. Bags left 500, the ZZT-BAIL-02 bail. FIBC WIP 413. Despatch 0."] },
  { id: 38, kind: "entry", proof: "subsidiary", title: "Subsidiary return", route: "/invoice/subsidiary",
    do: ["Main challan J1, commodity Laminated fabric, item PP UL Fabric With UV, 1,000 kg, KGS.", "Godown Roll Material. Nature of processing Job work. No new roll.", "The return consumes 900 PP and 100 LDPE from the Job In Others material."],
    check: ["Save."] },
  { id: 39, kind: "check", title: "Check Return JW", route: "/stock/analysis",
    do: ["Open the fabric detail."],
    check: ["Book 4,500. The fourteen 250 kg rolls are still 3,500. The other 1,000 is Return JW (Others) on the subsidiary challan.", "Consumption of JW: PP 900, LDPE 100. Factory owned PP stays 2,100 and LDPE stays 9,950."] },
  { id: 40, kind: "entry", proof: "jobSelf", title: "Job In Self", route: "/stock/mrn/without-po",
    do: ["Category Job In, sub-category Self. Godown FIBC Bag Godown. Item FIBC Bags.", "450 kg against ZZT-JW-1 sub code 1. 50 kg against sub code 2."],
    check: ["Save both lines."] },
  { id: 41, kind: "check", title: "Final stock report", route: "/stock/analysis",
    do: ["Refresh the stock report for today."],
    check: ["Bags 1,000: the 500 kg ZZT-BAIL-02 bail plus 500 from Job In Self. PP still at the job worker 550. UV still there 150.", "Fabric book 4,500 in fourteen 250 kg rolls. Laminated 312. Webbing 300. Loom WIP 1,380. FIBC WIP 413. Wastage 295. LLDPE 10,000."] },
];

/** Dated walk. Last day is the run day pinned by purchase P1. Offsets stay inside the FIBC despatch 7-day window. */
export const DATED_WALK_STEPS: WalkStep[] = [
  { id: 101, kind: "refuse", proof: "refuseNoStock", title: "Tape with no purchase", route: "/plant-reports", tab: "tape", dateOffset: -6,
    do: ["Load fills Tape Plant, date 6 days ago, PP 6,800, Filler 190, UV 60, wastage 50, PP Tapes 7,000 onto Bobbin.", "Press Save. Raw Material has no stock, so the save must refuse."],
    check: ["The refusal message is on screen. Stock is still 0. Then confirm the save was refused."] },
  { id: 102, kind: "entry", proof: "purchase", title: "Purchase P1", route: "/stock/mrn/without-po", dateOffset: -6,
    do: ["Store Inwards without PO. Party ZZ Test Supplier. Bill P1, challan P1. Date is 6 days ago.", "Raw Material: PP 10,000 rate 100, Filler 5,000 rate 30, LDPE 10,000 rate 150, LLDPE 10,000 rate 110, UV 10,000 rate 200.", "Roll Material: PP UL Fabric 1,000 rate 130, as rolls P1-1, P1-2, P1-3, P1-4 of 250 kg."],
    check: ["Save. The stock-report step is next."] },
  { id: 103, kind: "check", title: "Check purchases", route: "/stock/analysis", fromOffset: -6, toOffset: -6, reportType: 1,
    do: ["Load fills ZZ TEST WOVEN PVT LTD, Date From and Date To both 6 days ago, item wise, and runs the report."],
    check: ["PP 10,000, Filler 5,000, LDPE 10,000, LLDPE 10,000, UV 10,000 on Raw Material.", "Fabric 1,000 on Roll Material, four rolls of 250 kg. Openings 0."] },
  { id: 104, kind: "refuse", proof: "refuseBeforeReceipt", title: "Tape before the purchase date", route: "/plant-reports", tab: "tape", dateOffset: -7,
    do: ["Load fills the same tape entry, dated 7 days ago, one day before purchase P1.", "Press Save. Stock received on the purchase date cannot cover this earlier issue."],
    check: ["The refusal message is on screen. Purchase closings stay as purchased. Then confirm the save was refused."] },
  { id: 105, kind: "entry", proof: "jobin", title: "Job In Others J1", route: "/stock/mrn/without-po", dateOffset: -5,
    do: ["Same screen. Category Job In, sub-category Other. Challan J1, date 5 days ago, party ZZ Test Supplier.", "PP 2,000 and LDPE 200 onto Raw Material Godown."],
    check: ["Save."] },
  { id: 106, kind: "check", title: "Check job-in", route: "/stock/analysis", fromOffset: -5, toOffset: -5, reportType: 1,
    do: ["Load fills Date From and Date To 5 days ago and runs the report."],
    check: ["Factory owned closing stays PP 10,000 and LDPE 10,000. LLDPE 10,000.", "The Job In Others 2,000 PP and 200 LDPE are only in Recd For JW (Others) and Cl.Factory JW (Others)."] },
  { id: 107, kind: "entry", proof: "challan", title: "Challan 5A", route: "/invoice/challan", dateOffset: -4,
    do: ["ZZT-JW-1. Job worker ZZ Test Supplier. Godown Raw Material. Nature Job work. Date 4 days ago.", "PP 1,000 sub code 1. UV 200 sub code 2."],
    check: ["Save. UV is 200."] },
  { id: 108, kind: "check", title: "Check job send", route: "/stock/analysis", fromOffset: -4, toOffset: -4, reportType: 1,
    do: ["Load fills Date From and Date To 4 days ago and runs the report."],
    check: ["PP factory owned 9,000. The 2,000 Job In Others stays in Cl.Factory JW (Others). Sent 1,000.", "UV 9,800, sent 200."] },
  { id: 109, kind: "entry", proof: "tape", title: "Tape plant onto Bobbin", route: "/plant-reports", tab: "tape", dateOffset: -3,
    do: ["Tape tab, date 3 days ago. From Raw Material Godown, to Bobbin Godown.", "Consume PP 6,800, Filler 190, UV 60. Wastage 50. Product PP Tapes 7,000."],
    check: ["Save. Tapes must land on Bobbin."] },
  { id: 110, kind: "check", title: "Check Bobbin", route: "/stock/analysis", fromOffset: -3, toOffset: -3, reportType: 1,
    do: ["Load fills Date From and Date To 3 days ago and runs the report."],
    check: ["PP Tapes 7,000 on Bobbin Godown. Wastage 50. Filler 4,810, UV 9,740.", "PP factory owned 2,200. The 2,000 Job In Others stays in Cl.Factory JW (Others)."] },
  { id: 111, kind: "refuse", proof: "refuseCancelP1", title: "Cancel purchase after tape", route: "/stock/mrn/cancel",
    do: ["Load fills company ZZ TEST WOVEN PVT LTD and the inward number of purchase P1.", "Press Cancel. Raw Material PP is 4,200 kg, factory owned 2,200 plus Job In Others 2,000, and the receipt was 10,000, so cancel must refuse."],
    check: ["The refusal message is on screen. P1 stays posted. Then confirm the cancel was refused."] },
  { id: 112, kind: "entry", proof: "bobbinMove", title: "Bobbin to Loom", route: "/stock/warehouse-item-transfer", dateOffset: -3,
    do: ["Raw material transfer. PP Tapes 7,000 from Bobbin Godown to Loom Godown. Date 3 days ago."],
    check: ["Save."] },
  { id: 113, kind: "check", title: "Check tapes on Loom", route: "/stock/analysis", fromOffset: -3, toOffset: -3, reportType: 1,
    do: ["Load fills Date From and Date To 3 days ago and runs the report.", "Then set Date To to 4 days ago and run again."],
    check: ["On 3 days ago: Bobbin 0. PP Tapes 0, with Warehouse Transfer Out 7,000. Loom WIP 7,000 on Loom Godown, with Warehouse Transfer In 7,000.", "On 4 days ago: Loom WIP is still 0."] },
  { id: 114, kind: "entry", proof: "loom", title: "Loom rolls", route: "/plant-reports", tab: "loom", dateOffset: -2,
    do: ["Loom tab, date 2 days ago, shift A, loom 1.", "Twenty rolls of 250 kg, metre 1,000, gross 255, tare 5.", "Wastage 100 kg in the wastage field. Loom WIP consumed is 5,100 kg."],
    check: ["Save. The twenty rolls go straight to Roll Material Godown. The 100 kg goes to Wastage Godown."] },
  { id: 115, kind: "check", title: "Check loom", route: "/stock/analysis", fromOffset: -2, toOffset: -2, reportType: 1,
    do: ["Load fills Date From and Date To 2 days ago and runs the report."],
    check: ["Loom WIP left on Loom 1,900. Fabric 6,000. Wastage 150.", "Twenty 250 kg rolls are on Roll Material with the purchased four."] },
  { id: 116, kind: "entry", proof: "lamMove", title: "Rolls to Lamination", route: "/stock/warehouse-transfer", dateOffset: -1,
    do: ["Roll transfer. ZZT-L-I26L-00005 and ZZT-L-I26L-00006, Roll Material Godown to Lamination Godown. Type Loom. Date 1 day ago."],
    check: ["Save both rolls. Lamination entry only lists rolls already in Lamination Godown."] },
  { id: 117, kind: "entry", proof: "lamRolls", title: "Lamination rolls", route: "/stock/lamination", dateOffset: -1,
    do: ["Date 1 day ago. Laminate ZZT-L-I26L-00005 at gross 317, tare 4, net 313. Laminate ZZT-L-I26L-00006 at gross 316, tare 4, net 312.", "On the same screen: PP 100 and LDPE 50 from Raw Material, wastage 25."],
    check: ["Save once. Rolls, material and wastage post together."] },
  { id: 118, kind: "check", title: "Check coating", route: "/stock/analysis", fromOffset: -1, toOffset: -1, reportType: 1,
    do: ["Load fills Date From and Date To 1 day ago and runs the report."],
    check: ["PP factory owned 2,100. LDPE factory owned 9,950. Laminated 625. Fabric 5,500. Wastage 175. LLDPE still 10,000."] },
  { id: 119, kind: "entry", proof: "needle", title: "Needle rolls", route: "/stock/needle", dateOffset: -1,
    do: ["Date 1 day ago. Two webbing rolls: 300 and 200. Wastage 20 kg.", "The save consumes 520 kg of Loom WIP from Loom Godown."],
    check: ["Save."] },
  { id: 120, kind: "check", title: "Check webbing and tapes", route: "/stock/analysis", fromOffset: -1, toOffset: -1, reportType: 1,
    do: ["Load fills Date From and Date To 1 day ago and runs the report."],
    check: ["Loom WIP 1,380 on Loom Godown. Webbing 500 on Roll Material. Wastage 195."] },
  { id: 121, kind: "entry", proof: "fibcMove", title: "Fabric rolls to FIBC", route: "/stock/warehouse-transfer", dateOffset: 0,
    do: ["Roll transfer. Fabric rolls ZZT-L-I26L-00001 to 00004, Roll Material Godown to FIBC Bag Godown. Type Loom. Today's date."],
    check: ["Save all four. That is 1,000 kg of fabric."] },
  { id: 122, kind: "entry", proof: "lamFibc", title: "Laminated roll to FIBC", route: "/stock/warehouse-transfer", dateOffset: 0,
    do: ["Roll transfer. Laminated roll ZZT-L-I26L-00005L, Lamination Godown to FIBC Bag Godown. Type Loom. Today's date.", "The roll is 313 kg. Laminated fabric left on Lamination Godown is 312."],
    check: ["Save."] },
  { id: 123, kind: "entry", proof: "webFibc", title: "Webbing to FIBC", route: "/stock/warehouse-transfer", dateOffset: 0,
    do: ["Roll transfer. The 200 kg webbing roll, type Needle Loom, Roll Material Godown to FIBC Bag Godown. Today's date."],
    check: ["Save. FIBC WIP becomes 1,513."] },
  { id: 124, kind: "check", title: "Check before bail", route: "/stock/analysis", fromOffset: 0, toOffset: 0, reportType: 1,
    do: ["Load fills today to today and runs the report."],
    check: ["Fabric book 4,500. Laminated 312. Webbing 300. FIBC WIP 1,513. Wastage 195. Loom WIP 1,380."] },
  { id: 125, kind: "entry", proof: "gate", title: "Bail gate", route: "/stock/fibc-bailing", dateOffset: 0,
    do: ["Prepare yesterday's gate: FIBC wastage consumption 0 and the FIBC team row. Marketing order ZZ-MKT-1 quantity 20.", "Use Load. It does not move stock."],
    check: ["Today's bail can then save."] },
  { id: 126, kind: "entry", proof: "bail", title: "FIBC bail", route: "/stock/fibc-bailing", dateOffset: 0,
    do: ["Two bails, today, shift A: ZZT-BAIL-01 10 pieces 500 kg, and ZZT-BAIL-02 10 pieces 500 kg.", "Party ZZ Test Buyer, buyer order ZZ-BO-1, marketing ZZ-MKT-1.", "Wastage 100 kg, once for the post."],
    check: ["Post bailing. Bags 1,000 in two bails. Wastage Godown receives 100."] },
  { id: 127, kind: "check", title: "Check bags", route: "/stock/analysis", fromOffset: 0, toOffset: 0, reportType: 1,
    do: ["Load fills today to today and runs the report."],
    check: ["FIBC bags 1,000. FIBC WIP 413. Wastage 295."] },
  { id: 128, kind: "entry", proof: "despatchFabric", title: "Fabric to Despatch", route: "/stock/warehouse-transfer", dateOffset: 0,
    do: ["P1-1 through P1-4, Roll Material to Despatch. Party ZZ Test Buyer, purpose Sales, type UnLaminated. Today's date."],
    check: ["Save. Note the packing list number."] },
  { id: 129, kind: "entry", proof: "invFabric", title: "Fabric invoice", route: "/domestic-invoice", dateOffset: 0,
    do: ["Domestic invoice. Fabric 1,000 kg, rate 200, department SF, LR-1, buyer order ZZ-BO-1, terms 30 days. Today's date.", "Load also selects the packing list from the Despatch transfer. Amount 236,000."],
    check: ["Save."] },
  { id: 130, kind: "check", title: "Check fabric sale", route: "/stock/analysis", fromOffset: 0, toOffset: 0, reportType: 1,
    do: ["Load fills today to today and runs the report."],
    check: ["Fabric sales 1,000. Book 3,500, in the fourteen remaining 250 kg rolls."] },
  { id: 131, kind: "entry", proof: "fibcDespatch", title: "FIBC despatch", route: "/invoice/fibc", dateOffset: 0,
    do: ["Company ZZ TEST WOVEN PVT LTD, today's date. Pick party ZZ Test Buyer. Invoice no ZZT-FIBC-1.", "Tick only bail ZZT-BAIL-01: 10 pcs, 500 kg."],
    check: ["Save. ZZT-BAIL-01 leaves the list. ZZT-BAIL-02 stays waiting."] },
  { id: 132, kind: "entry", proof: "invBags", title: "Bag invoice", route: "/domestic-invoice", dateOffset: 0,
    do: ["Bags 500 kg, rate 150, department FG, LR-2, buyer order ZZ-BO-1, terms 30 days. Today's date.", "Load also selects the FIBC packing list. Amount 88,500."],
    check: ["Save."] },
  { id: 133, kind: "check", title: "Check bag sale", route: "/stock/analysis", fromOffset: 0, toOffset: 0, reportType: 1,
    do: ["Load fills today to today and runs the report."],
    check: ["Bag sales 500. Bags left 500, the ZZT-BAIL-02 bail. FIBC WIP 413. Despatch 0."] },
  { id: 134, kind: "entry", proof: "subsidiary", title: "Subsidiary return", route: "/invoice/subsidiary", dateOffset: 0, sourceOffset: -5,
    do: ["Main challan J1 dated 5 days ago, commodity Laminated fabric, item PP UL Fabric With UV, 1,000 kg, KGS. Issue date today.", "Godown Roll Material. Nature of processing Job work. No new roll.", "The return consumes 900 PP and 100 LDPE from the Job In Others material."],
    check: ["Save."] },
  { id: 135, kind: "check", title: "Check Return JW", route: "/stock/analysis", fromOffset: 0, toOffset: 0, reportType: 1,
    do: ["Load fills today to today and runs the report. Open the fabric detail."],
    check: ["Book 4,500. The fourteen 250 kg rolls are still 3,500. The other 1,000 is Return JW (Others).", "Consumption of JW: PP 900, LDPE 100. Factory owned PP stays 2,100 and LDPE stays 9,950. Cl.Factory JW (Others) PP 1,100 and LDPE 100."] },
  { id: 136, kind: "entry", proof: "jobSelf", title: "Job In Self", route: "/stock/mrn/without-po", dateOffset: 0,
    do: ["Category Job In, sub-category Self. Godown FIBC Bag Godown. Item FIBC Bags. Today's date.", "450 kg against ZZT-JW-1 sub code 1. 50 kg against sub code 2."],
    check: ["Save both lines."] },
  { id: 137, kind: "check", title: "Final stock report", route: "/stock/analysis", fromOffset: -6, toOffset: 0, reportType: 1,
    do: ["Load fills Date From 6 days ago, Date To today, and runs the report."],
    check: ["Bags 1,000: the 500 kg ZZT-BAIL-02 bail plus 500 from Job In Self. PP still at the job worker 550. UV still there 150.", "Fabric book 4,500. Laminated 312. Webbing 300. Loom WIP 1,380. FIBC WIP 413. Wastage 295. LLDPE 10,000."] },
  { id: 138, kind: "check", title: "Date-wise movement", route: "/stock/analysis", fromOffset: -6, toOffset: 0, reportType: 2,
    do: ["Load fills Date From 6 days ago, Date To today, date wise, and runs the report."],
    check: ["Seven day rows. Each opening equals the previous close. No closing is negative."] },
];

export function activeWalkSteps() {
  return readWalkModeSafe() === "old" ? WALK_STEPS : DATED_WALK_STEPS;
}

function readWalkModeSafe() {
  try {
    return localStorage.getItem("zz-test-walk-mode") === "old" ? "old" : "dated";
  } catch {
    return "dated";
  }
}

function stepById(id: number | null) {
  if (id == null) return undefined;
  return WALK_STEPS.find((step) => step.id === id) ?? DATED_WALK_STEPS.find((step) => step.id === id);
}

function loadingStep() {
  return stepById(loadingWalkStep());
}

/** Document date for the step Load is filling. Old-walk steps stay on today. */
export function walkLoadDate() {
  return walkDate(loadingStep()?.dateOffset ?? 0);
}

export function walkLoadFrom() {
  const step = loadingStep();
  return walkDate(step?.fromOffset ?? step?.dateOffset ?? 0);
}

export function walkLoadTo() {
  const step = loadingStep();
  return walkDate(step?.toOffset ?? step?.dateOffset ?? 0);
}

export function walkLoadReportType(): 0 | 1 | 2 {
  return loadingStep()?.reportType ?? 1;
}

export function walkLoadSourceDate() {
  const step = loadingStep();
  return walkDate(step?.sourceOffset ?? step?.dateOffset ?? 0);
}

export function walkStepDate(step: WalkStep) {
  return walkDate(step.toOffset ?? step.dateOffset ?? 0);
}
