import { useEffect, useState } from "react";
import { Field, TextArea } from "./fields";
import { FormModal } from "./form-modal";

// ============================================================================
// تأكيد الإجراءات الحساسة وطلب سببها بنافذة النظام نفسه (بدل window.confirm/prompt التي تبدو خارج المنصة
// وتقطع لغتها). تُستدعى من أي مكان وتُرجع وعداً: const ok = await confirmAction({...}).
// ============================================================================

interface BaseOptions {
  title: string;
  message?: string;
  confirmLabel: string;
  /** إجراء لا رجعة فيه: زر أحمر. */
  danger?: boolean;
}

type Request =
  | (BaseOptions & { kind: "confirm"; resolve: (ok: boolean) => void })
  | (BaseOptions & { kind: "reason"; label: string; placeholder?: string; resolve: (reason: string | null) => void });

let current: Request | null = null;
const listeners = new Set<(r: Request | null) => void>();

function show(request: Request | null) {
  current = request;
  listeners.forEach((l) => l(request));
}

/** نعم/لا لإجراء حساس (إيقاف، قفل، حظر). */
export function confirmAction(options: BaseOptions): Promise<boolean> {
  return new Promise((resolve) => show({ ...options, kind: "confirm", resolve }));
}

/** سبب إلزامي لإجراء (رفض، إعادة) يُحفظ معه؛ null إن تراجع المستخدم. */
export function askReason(options: BaseOptions & { label?: string; placeholder?: string }): Promise<string | null> {
  return new Promise((resolve) => show({ ...options, label: options.label ?? "السبب", kind: "reason", resolve }));
}

/** مضيف النافذة: يُركَّب مرة واحدة في جذر التطبيق. */
export function DialogHost() {
  const [request, setRequest] = useState<Request | null>(current);
  const [reason, setReason] = useState("");
  useEffect(() => {
    listeners.add(setRequest);
    return () => void listeners.delete(setRequest);
  }, []);
  useEffect(() => setReason(""), [request]);

  if (!request) return null;
  const close = () => {
    if (request.kind === "confirm") request.resolve(false);
    else request.resolve(null);
    show(null);
  };
  const submit = () => {
    if (request.kind === "confirm") request.resolve(true);
    else request.resolve(reason.trim());
    show(null);
  };

  return (
    <FormModal open onClose={close} title={request.title} submitLabel={request.confirmLabel} danger={request.danger}
      canSubmit={request.kind === "confirm" || reason.trim().length > 0} onSubmit={submit} cancelLabel="تراجع">
      {request.message && <p className="text-sm leading-6 text-muted">{request.message}</p>}
      {request.kind === "reason" && (
        <Field label={request.label} required hint="يُحفظ مع الإجراء في سجل التدقيق">
          <TextArea value={reason} onChange={(e) => setReason(e.target.value)} rows={3} maxLength={500} placeholder={request.placeholder} data-autofocus />
        </Field>
      )}
    </FormModal>
  );
}
