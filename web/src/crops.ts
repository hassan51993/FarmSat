/** The crops FarmSat knows (the same list as GET /api/crops). Tree crops need no planting date. */
export type CropKey = 'wheat' | 'maize' | 'berseem' | 'potato' | 'tomato' | 'citrus' | 'olive' | 'date-palm';

export const CROPS: { key: CropKey; ar: string; en: string; perennial: boolean }[] = [
  { key: 'wheat', ar: 'قمح', en: 'Wheat', perennial: false },
  { key: 'maize', ar: 'ذرة', en: 'Maize', perennial: false },
  { key: 'berseem', ar: 'برسيم', en: 'Berseem clover', perennial: false },
  { key: 'potato', ar: 'بطاطس', en: 'Potato', perennial: false },
  { key: 'tomato', ar: 'طماطم', en: 'Tomato', perennial: false },
  { key: 'citrus', ar: 'موالح (برتقال، يوسفي، ليمون)', en: 'Citrus', perennial: true },
  { key: 'olive', ar: 'زيتون', en: 'Olive', perennial: true },
  { key: 'date-palm', ar: 'نخيل', en: 'Date palm', perennial: true },
];

export const isPerennial = (key: string) => CROPS.find((c) => c.key === key)?.perennial ?? false;

/** The crop part of a request: nothing without a crop, and no planting date for a tree crop. */
export function cropOf(crop: string, planted: string): { crop?: string; planted?: string } {
  if (!crop) return {};
  return isPerennial(crop) ? { crop } : { crop, planted };
}
