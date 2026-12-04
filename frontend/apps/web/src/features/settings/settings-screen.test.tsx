import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import * as client from "@smartrep/api-client";
import { api } from "../../lib/api";
import { SettingsScreen } from "./settings-screen";

const logout = vi.fn();
vi.mock("../../lib/auth", () => ({
  useAuth: () => ({ user: { id: "u1", fullName: "أحمد", userName: "rep1", roles: [], permissions: [], scopeLevel: "Own", mustChangePassword: true }, logout }),
}));
vi.mock("@smartrep/api-client", async (original) => ({ ...(await original<typeof client>()), postAuthChangePassword: vi.fn() }));

const changePassword = () => {
  const { container } = render(<QueryClientProvider client={new QueryClient()}><SettingsScreen /></QueryClientProvider>);
  const [current, next, confirm] = container.querySelectorAll<HTMLInputElement>('input[autocomplete$="-password"]');
  fireEvent.change(current!, { target: { value: "Temp_Passw0rd!" } });
  fireEvent.change(next!, { target: { value: "new-passw0rd-2026" } });
  fireEvent.change(confirm!, { target: { value: "new-passw0rd-2026" } });
  fireEvent.click(screen.getByRole("button", { name: "تغيير كلمة المرور" }));
};

/** F1.3/F1.12: تغيير كلمة المرور يُبقي جلسة هذا الجهاز بتجديدها (توكن بالبصمة الجديدة وملف بلا «يجب التغيير»)، لا خروجاً. */
describe("تغيير كلمة المرور من الإعدادات", () => {
  beforeEach(() => { logout.mockClear(); vi.mocked(client.postAuthChangePassword).mockResolvedValue(undefined); });
  afterEach(() => vi.restoreAllMocks());

  it("يجدد الجلسة بعد التغيير ولا يخرج المستخدم", async () => {
    const refresh = vi.spyOn(api, "refreshSession").mockResolvedValue(true);
    changePassword();

    await waitFor(() => expect(refresh).toHaveBeenCalledOnce());
    expect(client.postAuthChangePassword).toHaveBeenCalledWith({ currentPassword: "Temp_Passw0rd!", newPassword: "new-passw0rd-2026" });
    expect(logout).not.toHaveBeenCalled();
  });

  it("وإن تعذر التجديد يخرج ليدخل بكلمته الجديدة", async () => {
    vi.spyOn(api, "refreshSession").mockResolvedValue(false);
    changePassword();

    await waitFor(() => expect(logout).toHaveBeenCalledOnce());
  });
});
