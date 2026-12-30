# NewERA POS

A native Windows POS application built with C# and Windows Forms.

## Download

Download `dist-native/NewERA-POS.exe`. The executable is self-contained and does not require Node.js or Java.

Instructions for employees, in English and Chinese: [Staff Guide](<dist-native/NewERA-POS Staff Guide.docx>).

## Features

- Native Windows touchscreen interface
- Swipe (or drag with the mouse) to scroll search results and the current order; a swipe never taps the button under it
- Chinese-first menu with optional English translation
- Category-based menu navigation, with each item's code shown beside its price
- A separate 外卖 (Takeaway) category holds the takeaway dishes at takeaway prices, split into sub-categories, including the standard drink categories
- A category named like `外卖 > 汤 (Soup)` shows as a sub-category inside 外卖
- Restaurant mode with tables 1-25; a table shows as busy (red, with what it owes) from the moment an order is placed until it is marked paid
- Takeaway mode with customer name and optional phone number
- Discount (10/15/20% or any percentage) that applies to food only, not drinks
- Service charge (10/15/20% or any percentage) on the whole bill, food and drinks, before the discount
- Per-order price editing: tap an item's price in the current order to type a different price for that order only; the menu price is never changed
- Menu item prices use the same touchscreen number pad as order price edits
- Optional compact receipt printing on printer 1 for large orders at 60% font scale
- Every order prints a front-of-house slip and a customer receipt on printer 1, and two kitchen slips on printer 2 (see [Receipts](#receipts))
- End-of-day receipt (日结): the day's restaurant orders and takeaways, discounts, service charges and unpaid tables, printed on printer 1
- Menu item, category, and price management, with search by name, code, or price
- Add-ons and No / Less requests attach to the last food dish tapped, apply to every portion on that line, and share one menu page
- The main page shows every category, and every category shows all its items, on one page; long lists use smaller tiles instead of scrolling
- Local order and menu storage
- Windows receipt-printer support
- Offline operation

## Receipts

| Receipt | Printer | Contents |
| --- | --- | --- |
| Front of house | 1 | **外卖 TAKEAWAY** or **桌号 TABLE n** in bold, takeaway name and phone, every item in Chinese with English in small, note and total |
| Customer | 1 | Restaurant name, VAT number, table or takeaway details, every item in English with its price, note, subtotal, discount, VAT (the service charge) and total; printed 15% larger than the other receipts' body text |
| Kitchen (2 copies) | 2 | The same heading as front of house, food only, in Chinese with English in small, and the note; no prices. Drink-only orders are skipped |

## Tables

Tap the table button on the order panel to open the table picker. Free tables are white; a table with an unpaid bill is red and shows the amount owed. Tapping a busy table lets you **view or change the order**, print one compact customer receipt for the table, or mark it **paid**, which frees it. The customer receipt prints on printer 1 at 60% font scale. Takeaway orders never make a table busy.

### Changing a placed order

**View or change the order** puts the placed order on the order panel, where dishes, quantities, prices, the note, discount and service charge can all be changed. A table has one order: dishes tapped in before choosing a busy table are added to it. **Save changes & Print** keeps the same order number and prints:

- printer 1: an updated front-of-house slip (no customer receipt; print that from the table when the bill is wanted)
- printer 2: two copies of only what changed (**取消 CANCEL**, **改 ALTER** for different add-ons, **加菜 ADD**, and the note). Nothing prints in the kitchen for drink or price changes.

**Discard** leaves the placed order as it was. Saving with every line removed cancels the order, frees the table and leaves it out of the end-of-day figures. Takeaway orders cannot be changed.

## Editing a price on an order

In the current order, tap an item's price to type a different price for that order only. An edited price shows in amber with the menu price beside it, and **Use menu price** puts it back. The menu itself is never changed, the discount and service charge use the price you typed, and the next order starts from the menu price again. Tapping the same dish again adds a fresh line at the menu price. Items with no menu price yet show "No price · tap to set".

Menu item prices can be edited with the same touchscreen number pad from the item editor. Clear the discount or service charge independently with its **Clear** button. For a large order, tap **Printer 1** in the order header to toggle compact text on both printer 1 receipts; printer 2 remains unchanged. The compact-print choice resets after the order is placed or cleared.

## Discount and service charge

The discount is taken off the **food** total only. The service charge is worked out on the **whole** bill (food and drinks) before the discount, so on a food-only order the same percentage gives the same amount for both. With drinks, the service charge is larger. For example, 10% of each on £40 of food and £10 of drinks is a £4.00 discount, £5.00 service charge and £51.00 to pay. Food and drinks are told apart by menu category, so check that each item sits in the right category.

Discount and service-charge amounts are rounded to the nearest £0.10; exact 5p ties round up.

## End of day

The **End of day** button opens a page with today's totals, including a drinks count and drinks total (before any service charge), and every order placed today, newest first, with bills still unpaid from earlier days listed below them. Tap an order to see its dishes, note, discount, service charge and total; cancelled orders are marked and not counted.

- **Search** by order number, table number, customer name, phone number, dish name or code, or note. A number finds that order and that table; `#12` finds only order 12.
- **Reprint** the selected order's customer receipt or front-of-house slip on printer 1, or its two kitchen slips on printer 2. Reprinted front and kitchen slips are marked **重打 REPRINT**.

**Print end-of-day receipt** prints the summary, with the drinks total, on printer 1, and **Close** leaves without printing. Orders placed after midnight count towards the next day.

## Menu data

`dist-native/menu.json` contains the menu categories and items. The file is stored beside the executable.

## Build

Requires the .NET 8 Windows SDK:

```powershell
dotnet restore .\NewERA.POS.Native\NewERA.POS.Native.csproj
dotnet publish .\NewERA.POS.Native\NewERA.POS.Native.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -o .\dist-native
