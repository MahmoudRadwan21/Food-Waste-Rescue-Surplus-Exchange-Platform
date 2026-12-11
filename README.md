# Food Waste Rescue & Surplus Exchange Platform

CSAI 202 - Introduction to Database Systems, Zewail City.

A web application where food providers publish surplus food, recipient organizations request and collect it, and administrators approve accounts and follow reports.

Stack: ASP.NET Core Razor Pages (.NET 10), raw SQL (no EF), SQL Server, HTML/CSS.

## 1. First-time setup

Requirements: .NET 10 SDK, SQL Server, SSMS, Git.

1. Clone the repository:

```
git clone https://github.com/MahmoudRadwan21/Food-Waste-Rescue-Surplus-Exchange-Platform.git
cd Food-Waste-Rescue-Surplus-Exchange-Platform
```

2. Create your own branch named after you (once):

```
git checkout -b YourName
git push -u origin YourName
```

3. Create the database: in SSMS open a New Query, paste the content of `Database/FoodWasteRescue_DB.sql` and run it.

4. Add the sample data: run every `Database/SampleData_*.sql` file the same way (New Query, paste, run). They are safe to run more than once.

5. Run the app:

```
dotnet run --project FoodWasteRescue.Web
```

Open http://localhost:5286

If your SQL Server instance name is different from the default, change the connection string on your machine only and never commit that change.

## 2. Demo accounts (Development mode)

| Role | Username | Password |
|---|---|---|
| Administrator | admin | Admin@123 |
| Provider | provider1 | Test@1234 |
| Recipient | recipient1 | Test@1234 |

New Provider and Recipient accounts start as Pending and cannot sign in until an administrator approves them.

## 3. Who owns what

Each person edits only their own folder.

| Part | Folder | Owner |
|---|---|---|
| A. Accounts, layout, shared code | `Pages/Account`, `Pages/Shared`, `Data`, `wwwroot` | Mahmoud |
| B. Provider screens | `Pages/Provider` | Yousef |
| C. Recipient screens | `Pages/Recipient` | Nour |
| D. Admin screens | `Pages/Admin` | Jana |

Exception: `Pages/Provider/Requests.*` (pickup requests and collections) belong to Nour. Yousef does not edit these two files, and builds the other Provider pages (dashboard, listings, add a listing, reports).

Shared files are changed only by Mahmoud: `_Layout.cshtml`, `site.css`, `site.js`, `Database.cs`, `Program.cs`, and the navigation partials. If you need a change there, ask first.

Use the `/Styleguide` page to see the ready-made components (cards, tables, badges, buttons, forms) and reuse them so every screen looks the same.

## 4. Database rules

- Never rename tables or columns and never change the allowed status values (for example `Available`, `Reserved`, `Pending`, `Accepted`). Other parts depend on them. If you need a schema change, tell Mahmoud first.
- All access to the database goes through the application, with parameterized SQL.
- Keep your queries in a file named after your part, for example `Database/Provider_Queries.sql`. Every statement that changes data must end with `ROLLBACK` in that file so it can be run safely.
- Put your own sample data in `Database/SampleData_YourPart.sql`. Use `IF NOT EXISTS` so it can run twice without duplicates.
- Never edit another person's file, and never press Save on a repo `.sql` file in SSMS. Use New Query and paste the content.

## 5. Daily Git routine

Start of the day:

```
git checkout main
git pull
git checkout YourName
git merge main
```

Finish of a tested step:

```
git status
git add path/to/your/files
git commit -m "Short clear message"
git push origin YourName
```

Then on GitHub open a Pull Request (base `main`, compare `YourName`), merge it, and do not delete your branch. After the merge run the start-of-day commands again.

Rules:

- Do not commit to `main` directly.
- Use `git add` with file names, not `git add .`, when you are not sure what changed.
- Always run `dotnet build` before you push. It must end with 0 errors.
- Write the pull request description: what you built, which pages, which SQL files.

## 6. Phase 1 deliverables

- Softcopy of all GUI pages (this project).
- Database backup with sample data (30-40 rows in the major tables).
- One `.sql` file with all application queries.
- Report with every screen and its function, with the course cover page.

Phase 2 adds the full logic with validation, the integrated layers, database creation scripts with sample data, and a 5 minute demo video.
