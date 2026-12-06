/** Where a known Item goes to have a price entered: the Record page with that Item chosen. */
export const recordPathFor = (productId: number, itemId: number) => `/record?product=${productId}&item=${itemId}`;
