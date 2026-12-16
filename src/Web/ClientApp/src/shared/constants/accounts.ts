// Account codes referenced by business rules in the UI.
// Keep these in sync with src/Infrastructure/Data/Seeds/AccountSeedData.cs.
export const ACCOUNT_CODES = {
  /** مساهمة الحكومة — used as the counter account for opening-balance registrations. */
  GOVERNMENT_CONTRIBUTION: '2111',
} as const;