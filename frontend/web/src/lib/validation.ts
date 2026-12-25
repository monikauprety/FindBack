// Mirrors the API's request validators. Keep the two in sync.
import { z } from 'zod';

/**
 * Client-side validation mirrors the server rules for fast feedback. The server re-validates everything;
 * these schemas never replace server-side validation.
 */
const phone = z
  .string()
  .trim()
  .min(6, 'Enter a phone number')
  .max(32, 'Phone number is too long')
  .regex(/^\+?[0-9 ()-]{6,32}$/, 'Use digits, spaces, +, - or brackets only');

const email = z.string().trim().min(1, 'Enter your email address').max(256).email('Enter a valid email address');

// FindBack's password rule for new Firebase accounts (at least 10 characters, at least 4 different ones). Set the same
// minimum under Firebase Authentication → Settings → Password policy so it is enforced on Firebase's side too.
const password = z
  .string()
  .min(10, 'Use at least 10 characters')
  .max(128, 'Password is too long')
  .refine((v) => new Set(v).size >= 4, 'Use at least 4 different characters');

export const signInSchema = z.object({
  email,
  password: z.string().min(1, 'Enter your password'),
});

export const registerSchema = z
  .object({
    fullName: z.string().trim().min(2, 'Enter your name').max(100),
    email,
    phoneNumber: phone,
    password,
    confirmPassword: z.string(),
    acceptPrivacyNotice: z.boolean().refine((v) => v, 'You need to accept the privacy notice to create an account'),
  })
  .refine((v) => v.password === v.confirmPassword, { path: ['confirmPassword'], message: 'Passwords do not match' });

/** Account details asked once, the first time a Google, Facebook or phone sign-in reaches FindBack. */
export const finishSchema = z.object({
  fullName: z.string().trim().min(2, 'Enter your name').max(100),
  phoneNumber: phone,
  acceptPrivacyNotice: z.boolean().refine((v) => v, 'You need to accept the privacy notice to create an account'),
});

export const emailOnlySchema = z.object({ email });

/** Firebase phone sign-in needs the international form, with the country code. */
export const phoneSignInSchema = z.object({
  phoneNumber: z.string().trim().regex(/^\+[1-9][0-9 ()-]{6,20}$/, 'Start with + and the country code, for example +977 98XXXXXXXX'),
});

export const smsCodeSchema = z.object({ code: z.string().trim().regex(/^\d{6}$/, 'Enter the 6-digit code from the text message') });

export const profileSchema = z.object({ fullName: z.string().trim().min(2, 'Enter your name').max(100), phoneNumber: phone });

const optionalShort = z.string().trim().max(60, 'Keep this under 60 characters').optional().or(z.literal(''));

export const reportSchema = z
  .object({
    type: z.enum(['Lost', 'Found']),
    title: z.string().trim().min(3, 'Give the item a short title (at least 3 characters)').max(120),
    categoryId: z.number({ message: 'Choose a category' }).int().positive('Choose a category'),
    description: z.string().trim().min(10, 'Describe the item in at least 10 characters').max(2000),
    eventDate: z.string().regex(/^\d{4}-\d{2}-\d{2}$/, 'Choose a date'),
    color: optionalShort,
    brand: optionalShort,
    model: optionalShort,
    material: optionalShort,
    size: optionalShort,
    identifyingMarks: z.string().trim().max(500).optional().or(z.literal('')),
    identifierType: z.enum(['SerialNumber', 'Imei', 'DocumentNumber', 'Other']).optional(),
    identifierValue: z.string().trim().max(80).optional().or(z.literal('')),
    placeId: z.number().int().positive().nullable().optional(),
    placeName: z.string().trim().max(120).optional().or(z.literal('')),
    placeArea: z.string().trim().max(120).optional().or(z.literal('')),
    placeDetail: z.string().trim().max(200).optional().or(z.literal('')),
    preferredContactMethod: z.enum(['Email', 'Phone', 'EmailOrPhone', 'InApp']),
    holdingArrangement: z.enum(['WithFinder', 'HandedToOffice', 'HandedToSecurity', 'Other']).optional(),
    holdingLocation: z.string().trim().max(200).optional().or(z.literal('')),
    withheldDetails: z.string().trim().max(500).optional().or(z.literal('')),
    /** Up to three; unused ones stay empty. */
    questions: z.array(z.string().trim().max(200)).max(3),
  })
  .superRefine((v, ctx) => {
    const today = new Date();
    const limit = new Date(today.getFullYear(), today.getMonth(), today.getDate() + 1);
    const [y, m, d] = v.eventDate.split('-').map(Number);
    if (new Date(y, m - 1, d) > limit) ctx.addIssue({ code: 'custom', path: ['eventDate'], message: 'The date cannot be in the future' });
    if (v.identifierValue && v.identifierValue.replace(/[^a-z0-9]/gi, '').length < 4)
      ctx.addIssue({ code: 'custom', path: ['identifierValue'], message: 'The identifier must contain at least 4 letters or digits' });
    if (v.identifierValue && v.identifierType === 'Imei' && !/^\d{15}$/.test(v.identifierValue.replace(/\D/g, '')))
      ctx.addIssue({ code: 'custom', path: ['identifierValue'], message: 'An IMEI has exactly 15 digits' });
    if (v.type === 'Found' && !v.holdingArrangement)
      ctx.addIssue({ code: 'custom', path: ['holdingArrangement'], message: 'Tell people where the item is being held' });
    if (v.type === 'Found') {
      const asked = v.questions.map((q) => q.trim().toLowerCase());
      if (asked.every((q) => !q)) ctx.addIssue({ code: 'custom', path: ['questions', 0], message: 'Ask at least one question, so you can tell the real owner' });
      asked.forEach((q, i) => {
        if (q && q.length < 5) ctx.addIssue({ code: 'custom', path: ['questions', i], message: 'Write a full question' });
        if (q && asked.indexOf(q) < i) ctx.addIssue({ code: 'custom', path: ['questions', i], message: 'You already ask this' });
      });
    }
  });

export type ReportFormValues = z.infer<typeof reportSchema>;

export const claimSchema = z.object({
  message: z.string().trim().min(20, 'Explain in at least 20 characters why you believe this is the item').max(1000),
  /** One answer for each of the finder's questions, all required. */
  answers: z.array(z.string().trim().min(1, 'Answer the question').max(500)),
  number: z.string().trim().max(80).refine((v) => !v || v.replace(/[^a-z0-9]/gi, '').length >= 4, 'The number must contain at least 4 letters or digits'),
  contactMethod: z.enum(['Email', 'Phone', 'EmailOrPhone', 'InApp']),
});

export const flagSchema = z.object({
  reason: z.enum(['Inaccurate', 'Offensive', 'Fraudulent', 'UnsafeImage', 'Other']),
  details: z.string().trim().min(5, 'Add a short explanation (at least 5 characters)').max(500),
});
