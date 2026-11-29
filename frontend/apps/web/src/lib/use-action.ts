import { useMutation, useQueryClient, type QueryKey } from "@tanstack/react-query";
import { errorMessage } from "@smartrep/shared";
import { toast } from "../components/ui/toast";

/** رسالة النجاح: عنوان، أو [عنوان، تفصيل]. */
type SuccessMessage = string | [title: string, detail?: string];

export interface ActionOptions<TVars, TResult> {
  run: (vars: TVars) => Promise<TResult>;
  /** ما يُعرض عند النجاح؛ يمكن أن يُبنى من النتيجة (رقم المستند مثلاً). */
  success?: SuccessMessage | ((result: TResult, vars: TVars) => SuccessMessage);
  /** عنوان رسالة الفشل؛ التفصيل سبب الرفض كما أعاده الخادم (NFR-14). */
  failure: string;
  /** البيانات التي تتغير بالعملية فتُعاد قراءتها. */
  invalidate?: QueryKey[];
  onSuccess?: (result: TResult, vars: TVars) => void;
}

/**
 * عملية تغيّر بيانات (حفظ، ترحيل، اعتماد...) بسلوك واحد في كل الشاشات: رسالة نجاح، إعادة قراءة ما تغيّر،
 * ورسالة فشل بسبب الرفض. تُغني عن تكرار useMutation + toast + invalidateQueries في كل نافذة.
 */
export function useAction<TVars = void, TResult = unknown>({ run, success, failure, invalidate, onSuccess }: ActionOptions<TVars, TResult>) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: run,
    onSuccess: (result, vars) => {
      const message = typeof success === "function" ? success(result, vars) : success;
      if (message) {
        const [title, detail] = Array.isArray(message) ? message : [message];
        toast.success(title, detail);
      }
      invalidate?.forEach((queryKey) => void queryClient.invalidateQueries({ queryKey }));
      onSuccess?.(result, vars);
    },
    onError: (error) => toast.error(failure, errorMessage(error)),
  });
}
