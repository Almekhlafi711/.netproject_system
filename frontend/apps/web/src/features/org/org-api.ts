import {
  getOrgBranches, getOrgCompany, getOrgTeams, getOrgTerritories, postOrgTeams, postOrgTeamsByIdDeactivate, postOrgTerritories,
  postOrgTerritoriesByIdDeactivate, putOrgTeamsById, putOrgTerritoriesById,
  type BranchResponse, type CompanyResponse, type CreateTeamCommand, type CreateTerritoryCommand, type TeamResponse, type TerritoryResponse,
  type UpdateTeamRequest, type UpdateTerritoryRequest,
} from "@smartrep/api-client";

// الهيكل التنظيمي على العميل المولَّد من العقد (F2.11): نقطة تُحذف من الخادم تُسقط فحص الأنواع في الشاشة التي تستخدمها.
// الشركة والفروع قراءة فقط: نسخة من نظام الشركة (ERP) تُحدَّث بالمزامنة ولا تُدار في المنصة (ADR-0007)؛ فلا دالة هنا
// لإنشائها أو تعديلها أو إيقافها، ولا نقطة لذلك في العقد. والمناطق والفرق لمدير المبيعات في فرعه (D5).

export type Company = CompanyResponse;
export type Branch = BranchResponse;
export type Territory = TerritoryResponse;
export type Team = TeamResponse;

export const orgApi = {
  company: () => getOrgCompany(),
  branches: (q: { page: number; pageSize: number; search?: string }) =>
    getOrgBranches({ Page: q.page, PageSize: q.pageSize, Search: q.search || undefined }),
  allBranches: () => getOrgBranches({ PageSize: 100 }),

  territories: () => getOrgTerritories({ PageSize: 200 }),
  createTerritory: (body: CreateTerritoryCommand) => postOrgTerritories(body),
  updateTerritory: (id: string, body: UpdateTerritoryRequest) => putOrgTerritoriesById(id, body),
  deactivateTerritory: (id: string) => postOrgTerritoriesByIdDeactivate(id),

  teams: () => getOrgTeams({ PageSize: 200 }),
  createTeam: (body: CreateTeamCommand) => postOrgTeams(body),
  updateTeam: (id: string, body: UpdateTeamRequest) => putOrgTeamsById(id, body),
  deactivateTeam: (id: string) => postOrgTeamsByIdDeactivate(id),
};
