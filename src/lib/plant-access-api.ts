import { useQuery } from "@tanstack/react-query";
import { getApiUrl } from "@/lib/api-config";
import { useAuth } from "@/lib/auth-context";
import { canViewAllLoomReports } from "@/lib/feature-flags";

/**
 * ERP-aligned plant rights (same LoginRights / erp_security flags as production ERP menu).
 *
 * | Portal surface              | ERP form                         | Right column / access_name      |
 * |-----------------------------|----------------------------------|---------------------------------|
 * | Loom Entry                  | FrmMISLOOMProductionEntryNew     | CrLoomEntry (open/save)         |
 * | Cutting Entry               | FrmCuttingEntry                  | DisRoll (menu open) / CrRoll    |
 * | Plant entry (consumption)   | FrmConsumptionMaster / tape plant| CrPlantConsumption              |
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
  isProductionAdmin: boolean;
  canViewAllUnits: boolean;
  canAccessPlantReports: boolean;
  canAccessPlantEntry: boolean;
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
  isProductionAdmin: false,
  canViewAllUnits: false,
  canAccessPlantReports: false,
  canAccessPlantEntry: false,
};

/** Apply ViewAllUsers / isproductionadmin so register viewers always get Plant Reports. */
function withViewAllReports(access: PlantAccess, username: string): PlantAccess {
  const legacyViewAll = canViewAllLoomReports(username);
  const canViewAllUnits = access.canViewAllUnits || access.isProductionAdmin || legacyViewAll;
  return {
    ...access,
    username: access.username || username,
    canViewAllUnits,
    canAccessPlantReports: access.canAccessPlantReports || canViewAllUnits,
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
      return withViewAllReports({ ...EMPTY, ...(data as PlantAccess), username: key }, key);
    }
  } catch {
    // Fall through to legacy endpoint / allow-list.
  }

  const legacy = await getLoomReportAccessFallback(key);
  return withViewAllReports({ ...EMPTY, ...legacy, username: key }, key);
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
      return "No ERP right for Plant Consumption (CrPlantConsumption). Ask IT to grant the same right used in production ERP.";
    case "reports":
      return "No ERP right for Loom Entry or Cutting Entry, and you are not a production-admin viewer. Ask IT to grant CrLoomEntry / DisRoll or isproductionadmin.";
  }
}
