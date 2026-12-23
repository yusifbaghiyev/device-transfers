# Device transfers and history

This is the part of Inventar that moves a device from one department or person to another and keeps the history of
every device. Inventar is an IT equipment inventory system I built. The system itself is private, so I cut this part
out to be read on its own. It runs on .NET 10 with EF Core, MediatR and PostgreSQL. A small web host and a few tables
for products and departments are added here so that it can run alone.

## The problem

A laptop is recorded in the warehouse. Somebody writes a transfer to accounting, and it may take a day until the
laptop is carried there. During that day the inventory must not say that the laptop is already in accounting, and
nobody should be able to start a second transfer of it. When it arrives and two people confirm that at the same
moment, it must move once. A year later the warehouse has another name and the laptop is written off, and the history
still has to show the names of that day.

## The rules

- A transfer is created as pending. The product moves only when the transfer is completed, and the two are saved in
  one transaction.
- A pending transfer can be edited or withdrawn. A completed one is history and stays as it is.
- A transfer has to move something: to another department, or to another worker inside the same department.
- A product has one pending transfer at a time. Two requests for the same product that arrive together wait for each
  other on a PostgreSQL advisory lock, so the later one sees the earlier.
- A transfer is completed once. If two people complete it at the same moment, the row version (`xmin`) lets one
  through and the other gets an error.
- Completion checks everything again: the destination is still active, the product still exists and is present, and
  the transfer still moves something. The transfer then takes the product's details and place as they are at that
  moment.
- Every product that is added, edited or removed gets a history entry in the same transaction. An entry keeps its own
  copy of the product's details and of the department names, so a later rename does not change it.
- Removing a product withdraws its pending transfer.
- The list is counted and paged in the database. In a search every word has to be found, each of them possibly in a
  different column, and Azerbaijani letters are folded: `muhasibatliq` finds `Mühasibatlıq`.

## Example

With the sample host running (see below), the requests in `src/DeviceTransfers.Api/requests.http` walk through one
laptop. Shortened, they answer like this:

```
POST /api/transfers   { "productId": 1, "toDepartmentId": 2, "toWorker": "Sevda", "notes": "with the charger" }
200  { "id": 2, "routeType": "Transfer", "fromDepartmentName": "Anbar", "fromWorker": "Vüsal",
       "toDepartmentName": "Mühasibatlıq", "toWorker": "Sevda", "isCompleted": false, "startedBy": "samir" }

POST /api/transfers   { "productId": 1, "toDepartmentId": 2 }
400  { "error": "This product already has a pending transfer. Complete or delete it first." }

PUT  /api/transfers/2/complete
204

PUT  /api/transfers/2/complete
400  { "error": "Transfer is already completed" }
```

After the laptop is also edited and removed, `GET /api/transfers/product/1` returns its history, newest
first. Reduced to the type, the two ends and the notes of each entry:

```
Removal   Mühasibatlıq, Sevda  ->  Removed                Product removed by samir
Update    Mühasibatlıq, Sevda  ->  Mühasibatlıq, Sevda    Product updated: Model: Latitude 5440 → Latitude 5450
Transfer  Anbar, Vüsal         ->  Mühasibatlıq, Sevda    without the charger
New                                Anbar, Vüsal           Added to the inventory
```

## Where to look

- `Domain/InventoryRoute.cs` is the transfer and the history entry. `RequireMove` and `RefreshSource` are there.
- `Application/Routes` has the four commands: `TransferInventory`, `UpdateRoute`, `DeleteRoute` and `CompleteRoute`.
  `ProductHistoryHandlers.cs` turns product events into history entries.
- `Persistence/InventoryRouteRepository.cs` takes the advisory lock and builds the list with its search and sort.
- `Persistence/SearchSql.cs` folds the letters inside the query, and `Application/SearchHelper.cs` does the same in
  memory for the words that were typed.
- `Persistence/InventoryDbContext.cs` maps `xmin` as the row version. `TransactionBehavior.cs` puts one transaction
  around a command and everything it triggers.
- `Catalog` stands in for the products module of the full system. The transfers reach it only through
  `IProductCatalog` and `IProductTransfers`, and hear about product changes as events.
- `src/DeviceTransfers.Api` is the sample host.

The tests are the most exact description of the rules. Each test name is one rule. The two tests about requests that
arrive together do not depend on timing: they hold a table lock that lets both requests read and makes them wait
before they save.

## How to run

The tests need the .NET 10 SDK and Docker. The database tests start PostgreSQL in a container of their own.

```
dotnet test
```

The sample host needs a database, which the compose file provides:

```
docker compose up -d
dotnet run --project src/DeviceTransfers.Api
```

It listens on `http://localhost:5000` and creates its tables on the first start. EF Core logs one failed query then,
for a migrations table that is not there yet. The `X-User` header of a request says who is acting.

## What is not here

In the full system a transfer can carry photos of the device as it is handed over. A person who may not transfer
directly sends a request that somebody else approves. People sign in and each action has its own permission. A
completed transfer is announced. Products, departments and categories are a module of their own. None of that is in
this repository, and neither are the pages.

A few limits are worth knowing:

- The sample host has no sign-in. It believes the `X-User` header, so it is for a developer's machine only.
- Times are the server's local time, stored without a zone. The system is used in one time zone.
- One pending transfer per product is kept by the code under the lock, not by a database constraint. Something that
  writes to the table without taking the lock is not stopped.
- The search reads every row the other filters leave. That suits the inventory of one organisation. A much larger
  table would need a trigram index.

There is no licence file. The code is published to be read.
