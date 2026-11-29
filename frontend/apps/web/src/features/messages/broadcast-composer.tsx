import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Megaphone } from "lucide-react";
import { errorMessage } from "@smartrep/shared";
import { Button } from "../../components/ui/button";
import { Field, SelectInput, TextArea, TextInput } from "../../components/ui/fields";
import { Modal } from "../../components/ui/overlay";
import { toast } from "../../components/ui/toast";
import { messagesApi, roleLabels, type Audience, type Contact, type Priority } from "./messages-api";

const audienceOptions: { value: Audience; label: string }[] = [
  { value: "Team", label: "فريقي" },
  { value: "Branch", label: "الفرع" },
  { value: "Company", label: "الشركة كاملة" },
  { value: "Selected", label: "تحديد أشخاص" },
];

/**
 * إنشاء إعلان لجمهور. الخادم يتحقق من أن الجمهور ضمن نطاق المرسل
 * (المشرف لفريقه، مدير المبيعات لفرعه، المدير العام للشركة) ويعيد سبب الرفض بالعربية.
 */
export function BroadcastComposer({ open, onClose, contacts }: { open: boolean; onClose: () => void; contacts: Contact[] }) {
  const queryClient = useQueryClient();
  const [subject, setSubject] = useState("");
  const [body, setBody] = useState("");
  const [audience, setAudience] = useState<Audience>("Team");
  const [priority, setPriority] = useState<Priority>("Normal");
  const [selected, setSelected] = useState<string[]>([]);

  const reset = () => {
    setSubject("");
    setBody("");
    setAudience("Team");
    setPriority("Normal");
    setSelected([]);
  };

  const create = useMutation({
    mutationFn: () =>
      messagesApi.createBroadcast({
        subject: subject.trim(),
        body: body.trim(),
        priority,
        audience,
        recipientIds: audience === "Selected" ? selected : undefined,
      }),
    onSuccess: async () => {
      toast.success("أُرسل الإعلان", "سيصل لكل المستلمين في قائمة الإعلانات");
      reset();
      onClose();
      await queryClient.invalidateQueries({ queryKey: ["notify"] });
    },
    onError: (error) => toast.error("لم يُرسل الإعلان", errorMessage(error)),
  });

  const valid = subject.trim() && body.trim() && (audience !== "Selected" || selected.length > 0);

  return (
    <Modal
      open={open}
      onClose={onClose}
      title="إعلان جديد"
      footer={
        <>
          <Button onClick={onClose}>إلغاء</Button>
          <Button variant="primary" icon={<Megaphone className="size-4" />} disabled={!valid} loading={create.isPending} onClick={() => create.mutate()}>
            إرسال الإعلان
          </Button>
        </>
      }
    >
      <div className="space-y-4">
        <Field label="العنوان" required>
          <TextInput value={subject} onChange={(e) => setSubject(e.target.value)} maxLength={200} placeholder="مثال: اجتماع الفريق صباح الأحد" />
        </Field>
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <Field label="الجمهور">
            <SelectInput value={audience} onChange={(e) => setAudience(e.target.value as Audience)} options={audienceOptions} />
          </Field>
          <Field label="الأولوية">
            <SelectInput value={priority} onChange={(e) => setPriority(e.target.value as Priority)}
              options={[{ value: "Normal", label: "عادي" }, { value: "High", label: "مهم" }, { value: "Urgent", label: "عاجل" }]} />
          </Field>
        </div>
        <Field label="نص الإعلان" required>
          <TextArea value={body} onChange={(e) => setBody(e.target.value)} rows={4} maxLength={4000} />
        </Field>
        {audience === "Selected" && (
          <Field label={`المستلمون (${selected.length})`}>
            <div className="max-h-44 space-y-0.5 overflow-auto rounded-lg border border-line p-1">
              {contacts.map((c) => (
                <label key={c.userId} className="flex cursor-pointer items-center gap-2 rounded-md px-2 py-1.5 text-sm hover:bg-surface-alt">
                  <input type="checkbox" className="size-4 accent-primary" checked={selected.includes(c.userId)}
                    onChange={() => setSelected((s) => (s.includes(c.userId) ? s.filter((x) => x !== c.userId) : [...s, c.userId]))} />
                  {c.fullName}
                  <span className="text-xs text-faint">({c.roles.map((r) => roleLabels[r] ?? r).join("، ")})</span>
                </label>
              ))}
            </div>
          </Field>
        )}
      </div>
    </Modal>
  );
}
