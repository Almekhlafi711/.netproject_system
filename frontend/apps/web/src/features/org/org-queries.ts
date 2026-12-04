import { useQuery } from "@tanstack/react-query";
import { orgApi } from "./org-api";

// قراءات الهيكل المشتركة بين شاشتي المناطق والفرق ونماذجهما، بمفاتيح واحدة فيُبطلها أي تعديل في الهيكل (["org"]).
export const useBranchOptions = () => useQuery({ queryKey: ["org", "branches", "all"], queryFn: orgApi.allBranches, staleTime: 60_000 });
export const useTerritories = () => useQuery({ queryKey: ["org", "territories"], queryFn: orgApi.territories });
export const useTeams = () => useQuery({ queryKey: ["org", "teams"], queryFn: orgApi.teams });
