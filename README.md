# My Groceries

A phone-first, self-hosted grocery price tracker that answers one question at the shelf: **is this special really a deal?**

Scan a product and enter its shelf price. My Groceries compares the unit price with your own price history for that product, at every store you shop at, and gives a verdict: best price, deal, not a deal, or not enough history. The store's claimed "regular price" is shown, but it never decides the verdict.

The history fills up from prices you check at the shelf and from receipt photos. Receipts are read by an open-source vision model running on your own machine.

> Status: design phase. The vocabulary is in [`GLOSSARY.md`](GLOSSARY.md) and the decisions so far are in [`docs/adr/`](docs/adr/).

## License

[MIT](LICENSE)
