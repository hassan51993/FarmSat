export type Lang = 'en' | 'ar';

const en = {
  tagline: 'Crop health for your field from free satellite images',
  wip: 'Work in progress, not for production use.',
  step1: '1. Pick the field',
  coords: 'Coordinates',
  drawTab: 'Draw on the map',
  latlon: 'Latitude, longitude',
  radius: 'Radius in metres',
  sample: 'Try a sample field',
  latlonHelp: 'Type the two numbers like this: 30.4071, 30.3908',
  drawStart: 'Start drawing',
  drawAgain: 'Draw again',
  drawing: 'Click each corner on the map, then click the first point to close',
  drawnReady: 'The boundary is ready.',
  step2: '2. Settings',
  days: 'Last how many days',
  maxCloud: 'Max cloud %',
  demo: 'Demo data (no internet needed)',
  analyze: 'Analyze the field',
  analyzing: 'Fetching the image and computing…',
  trueColor: 'True colour',
  opacity: 'Opacity',
  imageDate: 'Image date',
  area: 'Area',
  cloudOverField: 'Cloud over the field',
  ndviMean: 'NDVI mean',
  saviMean: 'SAVI mean',
  source: 'Source',
  legendLow: 'sand',
  legendHigh: 'dense crop',
  ndmi: 'Moisture',
  ndmiMean: 'Moisture (NDMI)',
  legendDry: 'dry',
  legendWet: 'wet',
  trendTitle: 'Crop health over time',
  compareTitle: 'Compare two dates',
  compareHint: 'FarmSat uses the clearest image within 10 days of each date.',
  compareBefore: 'Before',
  compareAfter: 'After',
  compareButton: 'Compare',
  compareLoading: 'Fetching both images…',
  compareChange: 'Change',
  compareNdvi: 'NDVI',
  compareMean: (before: string, after: string, delta: string) => `NDVI mean ${before} → ${after} (${delta})`,
  compareShares: (up: string, down: string) => `Greener on ${up} of the field, less green on ${down}.`,
  legendLoss: 'less green',
  legendGain: 'greener',
  legendSame: 'no change',
  layerChange: 'Change',
  trendButton: 'Show the last 6 months',
  trendLoading: 'Reading every clear image… (can take a minute)',
  trendEmpty: 'No clear image of the field in this window.',
  trendSummary: (n: number, found: number, cloudy: number) => `${n} clear images (${found} dates found, ${cloudy} too cloudy).`,
  trendMedian: 'NDVI median',
  trendBand: 'middle 80% of the field',
  trendLow: 'weak or bare',
  trendTable: 'Show as a table',
  trendMoisture: 'NDMI median',
  metricNdvi: 'Crop health (NDVI)',
  metricNdmi: 'Moisture (NDMI)',
  wetness: { dry: 'dry', moist: 'moist', wet: 'wet' },
  date: 'Date',
  noAlerts: 'No health alerts.',
  alerts: 'Alerts',
  classesY: { bare: 'bare', weak: 'weak', moderate: 'moderate', healthy: 'healthy' },
  pdf: 'Download PDF report',
  pdfLoading: 'Making the PDF… (can take a minute)',
  language: 'العربية',
};

type Dict = typeof en;

const ar: Dict = {
  tagline: 'حالة الزرع في أرضك من صور القمر الصناعي المجانية',
  wip: en.wip,
  step1: '١. حدّد الأرض',
  coords: 'إحداثيات',
  drawTab: 'ارسم على الخريطة',
  latlon: 'خط العرض، خط الطول',
  radius: 'نص القطر بالمتر',
  sample: 'جرّب على حقل عيّنة',
  latlonHelp: 'اكتب الرقمين كده: 30.4071, 30.3908',
  drawStart: 'ابدأ الرسم',
  drawAgain: 'ارسم من جديد',
  drawing: 'دوس على الخريطة لكل ركن، وارجع لأول نقطة عشان تقفل',
  drawnReady: 'الحدود جاهزة.',
  step2: '٢. الإعدادات',
  days: 'آخر كام يوم',
  maxCloud: 'أقصى سحاب %',
  demo: 'بيانات تجريبية (من غير إنترنت)',
  analyze: 'حلّل الأرض',
  analyzing: 'بنجيب الصورة ونحسب…',
  trueColor: 'صورة طبيعية',
  opacity: 'الشفافية',
  imageDate: 'تاريخ الصورة',
  area: 'المساحة',
  cloudOverField: 'سحاب فوق الأرض',
  ndviMean: 'متوسط NDVI',
  saviMean: 'متوسط SAVI',
  source: 'المصدر',
  legendLow: 'رمل',
  legendHigh: 'زرع كثيف',
  ndmi: 'الرطوبة',
  ndmiMean: 'رطوبة الزرع (NDMI)',
  legendDry: 'ناشف',
  legendWet: 'مبلول',
  trendTitle: 'صحة الزرع على مدار الوقت',
  compareTitle: 'قارن بين تاريخين',
  compareHint: 'FarmSat بياخد أوضح صورة في حدود 10 أيام من كل تاريخ.',
  compareBefore: 'قبل',
  compareAfter: 'بعد',
  compareButton: 'قارن',
  compareLoading: 'بنجيب الصورتين…',
  compareChange: 'التغيير',
  compareNdvi: 'NDVI',
  compareMean: (before: string, after: string, delta: string) => `متوسط NDVI من ${before} لـ ${after} (${delta})`,
  compareShares: (up: string, down: string) => `الزرع اتحسن في ${up} من الأرض، وقلّ في ${down}.`,
  legendLoss: 'قلّ',
  legendGain: 'اتحسن',
  legendSame: 'زي ما هو',
  layerChange: 'التغيير',
  trendButton: 'اعرض آخر ٦ شهور',
  trendLoading: 'بنقرا كل صورة واضحة… (ممكن تاخد دقيقة)',
  trendEmpty: 'مفيش صورة واضحة للأرض في الفترة دي.',
  trendSummary: (n, found, cloudy) => `${n} صورة واضحة (لقينا ${found} تاريخ، ${cloudy} فيهم سحاب كتير).`,
  trendMedian: 'متوسط NDVI',
  trendBand: 'نص الأرض اللي في النص (80%)',
  trendLow: 'ضعيف أو مكشوف',
  trendTable: 'اعرض كجدول',
  trendMoisture: 'متوسط NDMI',
  metricNdvi: 'صحة الزرع (NDVI)',
  metricNdmi: 'الرطوبة (NDMI)',
  wetness: { dry: 'ناشف', moist: 'فيه رطوبة', wet: 'مبلول' },
  date: 'التاريخ',
  noAlerts: 'مفيش تنبيهات.',
  alerts: 'تنبيهات',
  classesY: { bare: 'مكشوف', weak: 'ضعيف', moderate: 'متوسط', healthy: 'كويس' },
  pdf: 'نزّل التقرير PDF',
  pdfLoading: 'بنعمل الـ PDF… (ممكن ياخد دقيقة)',
  language: 'English',
};

export const dictionaries: Record<Lang, Dict> = { en, ar };

/** ?lang=ar|en in the URL, then the saved choice, then the browser language. */
export function initialLang(): Lang {
  const q = new URLSearchParams(window.location.search).get('lang');
  if (q === 'ar' || q === 'en') return q;
  try {
    const saved = window.localStorage.getItem('farmsat.lang');
    if (saved === 'ar' || saved === 'en') return saved;
  } catch {
    /* storage may be off */
  }
  return navigator.language?.toLowerCase().startsWith('ar') ? 'ar' : 'en';
}

export function saveLang(lang: Lang) {
  try {
    window.localStorage.setItem('farmsat.lang', lang);
  } catch {
    /* storage may be off */
  }
  document.documentElement.lang = lang;
  document.documentElement.dir = lang === 'ar' ? 'rtl' : 'ltr';
}
