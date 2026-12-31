# NewERA POS

A native Windows POS application built with C# and Windows Forms.

## Download

- `dist-native/NewERA-POS.exe` is the till. Copy it to both PCs.
- `dist-native/NewERA-POS-Server.exe` and `dist-native/install-server.ps1` go on the host PC only (see [Two tills](#two-tills)).

Both programs are self-contained: no .NET, Node.js or Java needs to be installed.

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
- Two tills share one database on a host PC over the local network; menu changes and table status reach the other till within 2 seconds
- Windows receipt-printer support
- Works without internet

## Receipts

| Receipt | Printer | Contents |
| --- | --- | --- |
| Front of house | 1 | **外卖 TAKEAWAY** or **桌号 TABLE n** in bold, takeaway name and phone, every item in Chinese with English in small, note and total |
| Customer | 1 | Restaurant name, VAT number, table or takeaway details, every item in English with its price, note, subtotal, discount, VAT (the service charge) and total; table receipts and reprints use the same text size |
| Kitchen (2 copies) | 2 | The same heading as front of house, food only, in Chinese with English in small, and the note; no prices. Drink-only orders are skipped |

## Tables

Tap the table button on the order panel to open the table picker. Free tables are white; a table with an unpaid bill is red and shows the amount owed. Tapping a busy table lets you **view or change the order**, print one customer receipt for the table, or mark it **paid**, which frees it. The customer receipt prints on printer 1 at the same size as a customer receipt reprint. Takeaway orders never make a table busy.

### Changing a placed order

**View or change the order** puts the placed order on the order panel, where dishes, quantities, prices, the note, discount and service charge can all be changed. A table has one order: dishes tapped in before choosing a busy table are added to it. **Save changes & Print** keeps the same order number and prints:

- printer 1: an updated front-of-house slip (no customer receipt; print that from the table when the bill is wanted)
- printer 2: two copies showing the table details and only what changed (**取消 CANCEL**, **改 ALTER** for different add-ons, **加菜 ADD**, and changes to the note). Nothing prints in the kitchen for drink or price changes.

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

**Print end-of-day receipt** prints the summary, with the drinks total, on printer 1, and **Close** leaves without printing. The page and the receipt cover both tills. "Today" is the date on the host PC, so orders placed after midnight by its clock count towards the next day.

## Two tills

The menu, categories, tables, orders, order lines, add-ons and paid or cancelled status are kept in one SQLite database on the **host PC**, behind a small server (`NewERA-POS-Server.exe`). Both tills, including the one on the host, talk to the server over the local network. The database file is never shared over the network. Money is stored as whole pence.

How the tills behave:

- The server gives out order numbers and order times, so numbers are unique across both tills.
- A save, cancellation or **Mark paid** is refused if the other till changed the order since it was opened. The newer version is shown, with a list of what was not saved. Menu edits are checked the same way.
- A table has one order, even if both tills place it at the same moment.
- Nothing is printed or shown as placed until the server has saved it. If there is no answer, **Retry** repeats the same request, which cannot create a second order. This also holds if the till is closed and reopened.
- If printing fails, the order stays saved. The till offers **Retry**, and slips can be reprinted from **End of day**. A printer that is off may only queue the job in Windows, which the till cannot detect.
- While the server cannot be reached, the tills cannot place or change orders. The bottom of the order panel says so.
- Each order line keeps the name and price used when it was ordered.

### Setting up the host PC

1. Choose the PC that will be the host. In **Settings > System > Power**, set it never to sleep. It must be on whenever either till is in use.
2. Give it a **fixed IP address**, preferably as a DHCP reservation in the router, for example `192.168.1.10`. Do **not** use `192.168.1.12`, which is the kitchen printer.
3. In **Settings > Network & internet**, set the network to **Private**.
4. Close NewERA-POS on both PCs. Copy the other till's whole POS folder to the host, for example to `E:\till2`.
5. Put `NewERA-POS-Server.exe` and `install-server.ps1` in one folder. In PowerShell **as administrator**, in that folder, run (with your own folder paths):

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\install-server.ps1 -HostData "C:\NewERA POS" -SecondData "E:\till2"
   ```

6. Replace `NewERA-POS.exe` on both tills with the new one.

The script installs the server as a Windows service that starts at boot without anyone signing in, and adds the firewall rule **NewERA POS Server**: inbound TCP 5080, **Private** network profile only, local subnet only. The database is `C:\ProgramData\NewERA POS\pos.db`. To update the server later, run the script with no folders beside the new exe.

The server has no password. Anyone on the same local network could reach it, so keep customer Wi-Fi separate from the tills' network.

### Till settings and printers

On the host till, the server address is `localhost` (the default), so it keeps working if the router fails. On the other till, tap **NEWERA POS** at the top left, type the host's IP address and tap **Save and connect**. The address is stored in `settings.json` beside the exe.

Printers are chosen on each till and stored in its own `printers.json`. Each till has its own USB **printer 1**. Add the kitchen printer (`192.168.1.12`) in Windows on both PCs and choose it as **printer 2** on each.

### The one-time import

`-HostData` and `-SecondData` import the old `menu.json` and `orders` folders, including unpaid tables, in a single transaction. The old files are only read.

- The host's menu is kept. Differences in the second till's menu are listed and not imported.
- The host's orders keep their numbers. The second till's orders get the numbers that follow, with `原单号 Old #n` added to the order note.
- Amounts are stored as they were charged; nothing is recalculated.
- If any file cannot be read, nothing is imported. A second import is refused.

The list of what was imported is saved as `C:\ProgramData\NewERA POS\import-report.txt`. Do not take orders with the old program after importing: they would not reach the server.

### Backup and restore

Back up every day to a USB stick or another PC, using a new file name each time. It is safe while the tills are in use. In PowerShell as administrator:

```powershell
& "C:\Program Files\NewERA POS Server\NewERA-POS-Server.exe" backup "E:\pos-2026-12-30.db"
```

Copying `pos.db` by hand while the server runs can miss recent orders, so use the command.

To restore, close both tills first. Everything entered after the backup is lost, and the order numbers used since then are given out again.

```powershell
Stop-Service NewERAPOSServer
& "C:\Program Files\NewERA POS Server\NewERA-POS-Server.exe" restore "E:\pos-2026-12-30.db"
Start-Service NewERAPOSServer
```

The replaced database is kept beside `pos.db` with `.before-restore` at the end of its name.

To restore onto a replacement host PC, run `install-server.ps1` there without folders, then the three commands above.

## Menu data

The menu is in the server's database. Change it from either till with **Add item** and **Manage menu**. `dist-native/menu.json` is only the source for the one-time import; editing it afterwards has no effect.

## Build

Requires the .NET 8 (or newer) Windows SDK:

```powershell
dotnet test .\NewERA.POS.Tests

dotnet publish .\NewERA.POS.Native\NewERA.POS.Native.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -o .\dist-native

dotnet publish .\NewERA.POS.Server\NewERA.POS.Server.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -o .\dist-native
```

The projects are `NewERA.POS.Native` (the till), `NewERA.POS.Server` (the server), `NewERA.POS.Core` (rules and models used by both) and `NewERA.POS.Tests`.

.NET 8 stopped receiving security updates on 10 November 2026.
