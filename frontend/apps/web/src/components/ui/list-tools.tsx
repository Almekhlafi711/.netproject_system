import { Field, SearchInput, TextInput } from "./fields";

interface SearchState {
  search: string;
  setSearch: (value: string) => void;
  submit: () => void;
}

/** بحث الخادم في شريط الجدول مربوطاً بحالة القائمة (useListState): Enter يبحث، والمسح يعيد الكل. */
export function ListSearch({ list, placeholder }: { list: SearchState; placeholder: string }) {
  return (
    <div className="min-w-48 flex-1 sm:max-w-xs">
      <SearchInput value={list.search} onChange={list.setSearch} onSubmit={list.submit} placeholder={placeholder} />
    </div>
  );
}

/** حقلا «من» و«إلى» متجاوران داخل لوحة الفلاتر. */
export function DateRangeFields({ from, to, onChange }: { from: string; to: string; onChange: (range: { from: string; to: string }) => void }) {
  return (
    <div className="grid grid-cols-2 gap-2">
      <Field label="من"><TextInput type="date" value={from} max={to || undefined} onChange={(e) => onChange({ from: e.target.value, to })} /></Field>
      <Field label="إلى"><TextInput type="date" value={to} min={from || undefined} onChange={(e) => onChange({ from, to: e.target.value })} /></Field>
    </div>
  );
}
