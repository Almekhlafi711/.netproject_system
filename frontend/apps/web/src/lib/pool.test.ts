import { describe, expect, it } from "vitest";
import { forEachLimit } from "./pool";

describe("forEachLimit", () => {
  it("يعالج كل العناصر ولا يتجاوز حد التوازي", async () => {
    let running = 0;
    let peak = 0;
    const seen: number[] = [];
    const done = await forEachLimit([1, 2, 3, 4, 5, 6, 7], 3, async (n) => {
      running++;
      peak = Math.max(peak, running);
      await new Promise((r) => setTimeout(r, 5));
      seen.push(n);
      running--;
    });
    expect(done).toBe(7);
    expect(peak).toBe(3);
    expect(seen.sort()).toEqual([1, 2, 3, 4, 5, 6, 7]);
  });

  it("يكمل البقية ثم يرمي أول خطأ", async () => {
    const seen: number[] = [];
    await expect(forEachLimit([1, 2, 3], 2, async (n) => {
      if (n === 2) throw new Error("فشل 2");
      seen.push(n);
    })).rejects.toThrow("فشل 2");
    expect(seen.sort()).toEqual([1, 3]);
  });
});
