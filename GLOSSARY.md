# My Groceries

Personal grocery price tracking: recording what products cost, so a store's special can be judged against what you have actually paid before.

## Language

### Products

**Product**:
A generic grocery good, regardless of brand or size, such as "2% milk". Price history is kept per product.
_Avoid_: Item (when you mean the generic good), article

**Item**:
One specific brand and size of a product, usually identified by its barcode, such as "Natrel 2% milk 2 L". Each item belongs to exactly one product.
_Avoid_: Product (when you mean the specific package), SKU, variant

**Measure**:
How a product's unit price is counted: by weight, by volume, or by count. Each product has exactly one.
_Avoid_: Unit type, unit of measure

**Store**:
One specific grocery store location, recognized by where it is. Two branches of the same chain are two stores.
_Avoid_: Chain (when you mean one location), banner, shop

**Chain**:
A grocery brand that stores optionally belong to, such as Maxi or IGA. Receipt names are remembered per chain.
_Avoid_: Banner, company, store (when you mean the brand)

### Prices

**Sighting**:
One product's price at one store on one date, noting whether it was a special. It counts whether or not you bought it.
_Avoid_: Observation, price record, entry

**Special**:
A store's temporarily reduced shelf price on a product. "Sale" and "promo" mean the same thing.
_Avoid_: Deal (that is the verdict, not the store's claim)

**Condition**:
What you must do to get a special's price, such as buying a set quantity or being a member.
_Avoid_: Restriction, fine print

**Unit price**:
A price divided down to a standard quantity (per 100 g, per litre, per item), so different sizes and brands can be compared.
_Avoid_: Price per unit, rate

### Verdicts

**Verdict**:
The app's judgment of a price against your own price history for that product, at any store: best price, deal, not a deal, or not enough history.
_Avoid_: Rating, score

**Typical price**:
The middle of a product's recent unit prices in your history.
_Avoid_: Regular price (that is the store's claim), average price

**Best price**:
A verdict: the price is at or below the lowest recent unit price you have seen for the product.
_Avoid_: Lowest price, record

**Deal**:
A verdict: the price is clearly below the product's typical price, whatever the store claims.
_Avoid_: Special, bargain

### Receipts

**Receipt name**:
A chain's printed abbreviation for an item on its receipts, such as "NATRL 2% 2L", remembered once you have matched it to the item.
_Avoid_: Alias, receipt code, line text

### Spending

**Trip**:
One shopping visit to one store, ending in one receipt. Its total, taxes included, is the spending that can be sent to My Budget.
_Avoid_: Visit, purchase, order
