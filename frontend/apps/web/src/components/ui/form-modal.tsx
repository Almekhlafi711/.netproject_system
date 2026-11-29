import { useId, type KeyboardEvent, type ReactNode } from "react";
import { Button } from "./button";
import { Modal } from "./overlay";

/**
 * نافذة إدخال موحدة: النموذج وزرّا «إلغاء» و«تأكيد» في تذييل ثابت، وملخص اختياري بجانبهما (الإجمالي مثلاً).
 * Enter في أي حقل يؤكد (و Ctrl+Enter داخل نص متعدد الأسطر، أو دائماً في مستندات الأسطر)، والتأكيد لا يعمل وهو معطّل أو أثناء الحفظ،
 * فلا يتكرر الإرسال. أي زر آخر داخل النموذج لا يرسله.
 */
export function FormModal({
  open, onClose, title, children, onSubmit, submitLabel, submitIcon, submitting = false, canSubmit = true, danger, summary, size,
  cancelLabel = "إلغاء", hideSubmit, submitOnEnter = true,
}: {
  open: boolean;
  onClose: () => void;
  title: string;
  children: ReactNode;
  onSubmit: () => void;
  submitLabel: ReactNode;
  submitIcon?: ReactNode;
  submitting?: boolean;
  canSubmit?: boolean;
  /** إجراء لا رجعة فيه (إلغاء نهائي، رفض): زر أحمر. */
  danger?: boolean;
  /** ملخص بجانب الأزرار (الإجمالي، عدد المختار...). */
  summary?: ReactNode;
  size?: "md" | "lg";
  cancelLabel?: string;
  /** نافذة عرض بلا تأكيد (يبقى «إغلاق»). */
  hideSubmit?: boolean;
  /** false في مستندات الأسطر (كميات الأصناف): Enter بعد كتابة كمية لا يرحّل المستند كله. */
  submitOnEnter?: boolean;
}) {
  const id = useId();
  const ready = canSubmit && !submitting;

  const onKeyDown = (e: KeyboardEvent<HTMLFormElement>) => {
    if (e.key !== "Enter" || e.defaultPrevented || e.nativeEvent.isComposing) return;
    if (!submitOnEnter && !(e.ctrlKey || e.metaKey)) {
      if (e.target instanceof HTMLInputElement) e.preventDefault();
      return;
    }
    const target = e.target as HTMLElement;
    const multiline = target instanceof HTMLTextAreaElement;
    if (target instanceof HTMLButtonElement || (multiline && !(e.ctrlKey || e.metaKey))) return;
    if (!(target instanceof HTMLInputElement) && !multiline) return;
    e.preventDefault();
    if (ready && !hideSubmit) onSubmit();
  };

  return (
    <Modal
      open={open}
      onClose={onClose}
      title={title}
      size={size}
      footer={<>
        {summary && <div className="me-auto min-w-0 self-center text-sm text-muted">{summary}</div>}
        <Button onClick={onClose}>{hideSubmit ? "إغلاق" : cancelLabel}</Button>
        {!hideSubmit && (
          <Button type="submit" form={id} data-form-submit variant={danger ? "danger-solid" : "primary"} icon={submitIcon} loading={submitting} disabled={!ready}>
            {submitLabel}
          </Button>
        )}
      </>}
    >
      <form
        id={id}
        noValidate
        className="space-y-5"
        onKeyDown={onKeyDown}
        onSubmit={(e) => {
          e.preventDefault();
          const submitter = (e.nativeEvent as SubmitEvent).submitter;
          if (submitter && !submitter.hasAttribute("data-form-submit")) return;
          if (ready) onSubmit();
        }}
      >
        {children}
      </form>
    </Modal>
  );
}

/** مجموعة حقول بعنوانها في نموذج طويل (البيانات الأساسية، الائتمان، الموقع...)، بشبكة متجاوبة. */
export function FormSection({
  title, hint, icon, action, columns = 2, children,
}: { title?: string; hint?: string; icon?: ReactNode; action?: ReactNode; columns?: 1 | 2 | 3; children: ReactNode }) {
  const grid = columns === 1 ? "" : columns === 3 ? "sm:grid-cols-2 lg:grid-cols-3" : "sm:grid-cols-2";
  return (
    <section className="space-y-3">
      {title && (
        <div className="flex items-start justify-between gap-3">
          <div className="flex items-start gap-2">
            {icon && <span className="grid size-7 shrink-0 place-items-center rounded-lg bg-primary-soft text-primary [&>svg]:size-4" aria-hidden>{icon}</span>}
            <div>
              <h3 className="text-sm font-bold text-fg">{title}</h3>
              {hint && <p className="text-xs text-muted">{hint}</p>}
            </div>
          </div>
          {action}
        </div>
      )}
      <div className={`grid grid-cols-1 gap-3 ${grid}`}>{children}</div>
    </section>
  );
}
