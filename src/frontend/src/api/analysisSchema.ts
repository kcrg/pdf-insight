import { LosslessNumber, parse } from "lossless-json";
import { z } from "zod/mini";

const text = z.string().check(z.minLength(1));
const date = z.iso.date();
const jsonNumber = z.instanceof(LosslessNumber);

const analysisSchema = z.strictObject({
  document: z.strictObject({
    fileName: text,
    pages: z.pipe(
      z.pipe(
        jsonNumber,
        z.transform((value) => Number(value.value)),
      ),
      z.int().check(z.minimum(1)),
    ),
    language: z.nullable(z.string().check(z.regex(/^[a-z]{2}$/))),
    type: z.enum(["faktura", "umowa", "oferta", "raport", "inne"]),
    title: z.nullable(text),
    date: z.nullable(date),
  }),
  summary: text,
  keyPoints: z.array(text),
  entities: z.strictObject({
    organizations: z.array(text),
    people: z.array(text),
  }),
  amounts: z.array(
    z.strictObject({
      value: z.pipe(
        jsonNumber.check(
          z.refine((value) => Number.isFinite(Number(value.value))),
        ),
        z.transform((value) => value.value),
      ),
      currency: z.string().check(z.regex(/^[A-Z]{3}$/)),
      context: text,
    }),
  ),
  dates: z.array(z.strictObject({ date, context: text })),
  keywords: z.array(text),
  warnings: z.optional(z.array(z.enum(["partial_document"]))),
});

export type AnalysisResult = z.infer<typeof analysisSchema>;

export function readAnalysis(json: string): AnalysisResult | undefined {
  try {
    return analysisSchema.safeParse(parse(json)).data;
  } catch {
    return undefined;
  }
}
