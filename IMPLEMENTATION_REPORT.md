# ProofTrail | Dapper viva notes

## Database kaise banti hai?

1. Program.cs application start karta hai. Development mein ye DatabaseSetup.InitializeAsync ko call karta hai.
2. Data/SqlDatabase.cs configuration se connection string leta hai. SqlConnection SQL Server se connection banata hai.
3. Data/DatabaseSetup.cs pehle check karta hai ke database exist karti hai ya nahi. Agar database missing ho to CREATE DATABASE chalti hai.
4. Data/Schema.sql mein tables aur indexes ki SQL likhi hai. Dapper ka ExecuteAsync ye SQL chalata hai. IF OBJECT_ID check ki wajah se har startup pe tables dobara nahi bante.
5. PermissionSeeder roles aur default permissions create karta hai. Issuer ki permission Admin remove kar de to next startup pe woh automatically wapas nahi aati.

## Dapper ka kya kaam hai?

Dapper C# se SQL execute karwata hai aur query ke result ko C# objects mein map karta hai. Table banane aur update karne ki SQL developer khud likhta hai.

| Method | Kaam |
| --- | --- |
| ExecuteAsync | INSERT, UPDATE ya CREATE TABLE jaisi command chalana |
| ExecuteScalarAsync<int> | COUNT jaisi query se aik value lena |
| QuerySingleOrDefaultAsync<Institution> | Aik institution lena, record na ho to null |
| QueryAsync<AuditLog> | Audit log ki multiple rows ko objects mein lana |

## Identity aur Dapper mein kya farq hai?

Identity login, password hashing, roles aur lockout handle karti hai. IdentityStores/DapperUserStore.cs aur DapperRoleStore.cs data read aur save karte hain. Jab Admin koi permission change karta hai to RoleManager custom role store ko call karta hai aur SQL AspNetRoleClaims mein change karti hai.

## Credential issue karte waqt transaction kyun hai?

Services/CredentialWorkflow.cs mein credential save hota hai, signature banta hai aur ledger aur audit log ki entries add hoti hain. Agar audit entry fail ho jaye to rollback se baqi database changes bhi cancel ho jate hain. Commit ka matlab hai tamam changes aik saath save ho gaye.

## Do issuers aik hi waqt credential issue karen to kya hoga?

SQL Server ka sp_getapplock ledger par aik waqt mein aik writer ko append karne deta hai. Doosra writer wait karta hai aur pehle writer ke commit ke baad naya previous hash read karta hai. Unique index duplicate previous hash reject bhi karta hai.

## Code kis order mein parhna hai?

Program.cs → Data/DatabaseSetup.cs → Data/Schema.sql → Data/PermissionSeeder.cs → IdentityStores/DapperRoleStore.cs → Security/Permissions.cs → Controllers/IssuerController.cs → Services/CredentialWorkflow.cs → Services/CredentialSecurity.cs → Services/AuditLogger.cs
