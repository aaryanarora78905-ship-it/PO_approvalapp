import { useQuery } from "@tanstack/react-query";
import { getApiUrl } from "@/lib/api-config";
import { useAuth } from "@/lib/auth-context";
import { canViewAllLoomReports } from "@/lib/feature-flags";

/**
 * ERP-aligned plant rights (same LoginRights / erp_security flags as production ERP menu)
 * plus plantmaster entryuser/approvalauth allocation for which plants appear.
 *
 * | Portal surface              | ERP form                         | Right + allocation              |
 * |-----------------------------|----------------------------------|---------------------------------|
 * | Loom Entry                  | FrmMISLOOMProductionEntryNew     | CrLoomEntry                     |
 * | Loom Allocation             | Prod_LoomAlocationMaster         | Cr/Up/Del/DisLoomMaster         |
 * | Tape Plant Consumption      | frmProductionTapePlantConsumption| CrPlantConsumption + Tape Plant |
 * | View all units              | FrmMain.IsProductionadmin        | isproductionadmin (+ Prakash)   |
 */
export type PlantAccess = {
  username: string;
  canAccessLoomEntry: boolean;
  canCreateLoomEntry: boolean;
  canUpdateLoomEntry: boolean;
  canDeleteLoomEntry: boolean;
  canDisplayLoomEntry: boolean;
  canAccessCuttingEntry: boolean;
  canCreateRoll: boolean;
  canDisplayRoll: boolean;
  canAccessPlantConsumption: boolean;
  canCreatePlantConsumption: boolean;
  /** Any LoomMaster right, CrLoomEntry (ERP menu gate) or production-admin. */
  canAccessLoomAllocation: boolean;
  /** CrLoomMaster or production-admin (Save). */
  canCreateLoomAllocation: boolean;
  /** UpLoomMaster or production-admin. */
  canUpdateLoomAllocation: boolean;
  /** DelLoomMaster or production-admin. */
  canDeleteLoomAllocation: boolean;
  isProductionAdmin: boolean;
  canViewAllUnits: boolean;
  canAccessPlantReports: boolean;
  canAccessPlantEntry: boolean;
  /** CrPlantConsumption and Tape Plant allocated on plantmaster (or view-all). */
  canAccessTapePlant: boolean;
  allocatedPlants: string[];
  sourceNotes?: string;
};

const EMPTY: PlantAccess = {
  username: "",
  canAccessLoomEntry: false,
  canCreateLoomEntry: false,
  canUpdateLoomEntry: false,
  canDeleteLoomEntry: false,
  canDisplayLoomEntry: false,
  canAccessCuttingEntry: false,
  canCreateRoll: false,
  canDisplayRoll: false,
  canAccessPlantConsumption: false,
  canCreatePlantConsumption: false,
  canAccessLoomAllocation: false,
  canCreateLoomAllocation: false,
  canUpdateLoomAllocation: false,
  canDeleteLoomAllocation: false,
  isProductionAdmin: false,
  canViewAllUnits: false,
  canAccessPlantReports: false,
  canAccessPlantEntry: false,
  canAccessTapePlant: false,
  allocatedPlants: [],
};

function normalizeAccess(raw: Partial<PlantAccess> & Record<string, unknown>, username: string): PlantAccess {
  const allocated = Array.isArray(raw.allocatedPlants)
    ? (raw.allocatedPlants as unknown[]).map((p) => String(p ?? "").trim()).filter(Boolean)
    : Array.isArray(raw.AllocatedPlants)
      ? (raw.AllocatedPlants as unknown[]).map((p) => String(p ?? "").trim()).filter(Boolean)
      : [];
  const canConsumption = Boolean(raw.canAccessPlantConsumption);
  const viewAll = Boolean(raw.canViewAllUnits || raw.isProductionAdmin);
  const hasTape = allocated.some((p) => p.toLowerCase() === "tape plant");
  const canTapePlant =
    raw.canAccessTapePlant !== undefined
      ? Boolean(raw.canAccessTapePlant)
      : canConsumption && (viewAll || hasTape);

  return {
    ...EMPTY,
    ...raw,
    username: (raw.username as string) || username,
    allocatedPlants: allocated,
    canAccessTapePlant: canTapePlant,
    canAccessPlantConsumption: canConsumption,
  };
}

/** Apply ViewAllUsers / isproductionadmin so register viewers always get Plant Reports. */
function withViewAllReports(access: PlantAccess, username: string): PlantAccess {
  const legacyViewAll = canViewAllLoomReports(username);
  const canViewAllUnits = access.canViewAllUnits || access.isProductionAdmin || legacyViewAll;
  const hasTape = access.allocatedPlants.some((p) => p.toLowerCase() === "tape plant");
  const canAccessTapePlant =
    access.canAccessPlantConsumption && (canViewAllUnits || hasTape || access.canAccessTapePlant);
  return {
    ...access,
    username: access.username || username,
    canViewAllUnits,
    canAccessTapePlant,
    canAccessPlantReports:
      access.canAccessPlantReports ||
      canViewAllUnits ||
      access.canAccessLoomEntry ||
      canAccessTapePlant,
  };
}

async function getLoomReportAccessFallback(username: string): Promise<Partial<PlantAccess>> {
  try {
    const res = await fetch(getApiUrl(`/api/loom-report/access?username=${encodeURIComponent(username)}`));
    if (!res.ok) return {};
    const data = (await res.json().catch(() => ({}))) as Record<string, unknown>;
    return {
      canViewAllUnits: Boolean(data.canViewAll ?? data.canViewAllUnits),
      canAccessLoomEntry: Boolean(data.canAccessLoomEntry),
      canAccessCuttingEntry: Boolean(data.canAccessCuttingEntry),
      canAccessPlantReports: Boolean(data.canAccessPlantReports),
      isProductionAdmin: Boolean(data.isProductionAdmin),
      sourceNotes: "fallback:loom-report/access",
    };
  } catch {
    return {};
  }
}

export async function getPlantAccess(username: string): Promise<PlantAccess> {
  const key = username.trim();
  if (!key) return EMPTY;

  try {
    const res = await fetch(getApiUrl(`/api/plant-access?username=${encodeURIComponent(key)}`));
    const data = await res.json().catch(() => ({}));
    if (res.ok) {
      return withViewAllReports(normalizeAccess(data as Partial<PlantAccess> & Record<string, unknown>, key), key);
    }
  } catch {
    // Fall through to legacy endpoint / allow-list.
  }

  const legacy = await getLoomReportAccessFallback(key);
  return withViewAllReports(normalizeAccess({ ...EMPTY, ...legacy }, key), key);
}

export function usePlantAccess() {
  const { user } = useAuth();
  const username = user?.username?.trim() ?? "";
  return useQuery({
    queryKey: ["plant-access", username.toLowerCase()],
    queryFn: () => getPlantAccess(username),
    enabled: username.length > 0,
    staleTime: 5 * 60_000,
    retry: 1,
  });
}

export function plantAccessDeniedMessage(access: PlantAccess | undefined, area: "loom" | "cutting" | "plant" | "reports") {
  if (!access) return "Checking ERP plant rights…";
  switch (area) {
    case "loom":
      return "No ERP right for Loom Entry (CrLoomEntry). Ask IT to grant the same right used in production ERP.";
    case "cutting":
      return "No ERP right for Cutting Entry (DisRoll). Ask IT to grant the same right used in production ERP.";
    case "plant":
      return "No ERP right / plantmaster allocation for Plant Consumption. Ask IT to grant CrPlantConsumption and allocate plants.";
    case "reports":
      return "No ERP plant rights for this login (CrLoomEntry / CrPlantConsumption + plantmaster allocation), and you are not a production-admin viewer.";
  }
}
