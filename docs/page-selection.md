# Page selection semantics

All page numbers are **one-based** and ranges are inclusive.

The engine applies operations in a fixed order:

1. Build the union of the requested ranges. If no ranges are supplied (or the list is empty), use the whole document.
2. Apply the parity filter: all, odd, or even.
3. Reverse the resulting sequence if requested.

Examples for a 13-page document:

- All: `1, 2, 3, ..., 13`
- Even: `2, 4, 6, 8, 10, 12`
- Even + reverse: `12, 10, 8, 6, 4, 2`
- Range 5-100, even + reverse (for a sufficiently large document): `100, 98, ..., 6`

Overlapping ranges are treated as a union; a page is never selected twice. Out-of-document ranges are rejected rather than silently truncated. This prevents accidental print jobs with a different page set than the user requested.
