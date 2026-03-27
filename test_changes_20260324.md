# Test Plan — Changes 2026-03-24

## Overview

Two changes were made:

1. **Ungrouped schedules**: users in the same tenant can now view and edit ungrouped schedules (previously any user from any tenant could edit them).
2. **TenantAdmin access to Exception Types**: TenantAdmin can now create, edit, delete and restore exception types scoped to their own tenant (previously only Sysadmin and ITAdmin could).

---

## Prerequisites — Test Accounts

You need the following accounts set up before testing. Create them via Admin > Users if they don't exist.

| Account       | Role        | Tenant   | Notes                          |
|---------------|-------------|----------|--------------------------------|
| sysadmin      | Sysadmin    | Any      | Already exists                 |
| itadmin1      | IT Admin    | Any      | Needs access to Tenant A and B |
| tenantadmin_a | TenantAdmin | Tenant A | Must have TenantID = Tenant A  |
| tenantadmin_b | TenantAdmin | Tenant B | Must have TenantID = Tenant B  |
| user_a        | BasicUser   | Tenant A | Has UserTenantAccess to Tenant A with CanEdit = true |
| user_b        | BasicUser   | Tenant B | Has UserTenantAccess to Tenant B with CanEdit = true |
| user_a_ro     | BasicUser   | Tenant A | Has UserTenantAccess to Tenant A with CanEdit = **false** |

## Prerequisites — Test Data

You need these schedules set up in the database:

| Schedule          | Tenant   | In a Group? |
|-------------------|----------|-------------|
| Ungrouped_A       | Tenant A | No          |
| Ungrouped_B       | Tenant B | No          |
| Grouped_A         | Tenant A | Yes (Group A) |

---

## Part 1 — Ungrouped Schedule Access (Same-Tenant Rule)

### TC-01: BasicUser can edit an ungrouped schedule in their own tenant

1. Log in as `user_a` (Tenant A, CanEdit = true).
2. Go to **Schedules**.
3. Open **Ungrouped_A**.
4. **Expected**: Edit button/link is visible and functional. You can save changes.

### TC-02: BasicUser cannot edit an ungrouped schedule in a different tenant

1. Log in as `user_b` (Tenant B).
2. Attempt to navigate directly to the edit URL of **Ungrouped_A** (e.g. `/Schedule/Edit/{id}`).
3. **Expected**: Access is denied or redirected. The user cannot save changes to Ungrouped_A.

### TC-03: Read-only tenant access does not grant edit on ungrouped schedule

1. Log in as `user_a_ro` (Tenant A, CanEdit = **false**).
2. Open **Ungrouped_A**.
3. **Expected**: Edit button is **not** visible. Attempting to POST an edit directly returns access denied.

### TC-04: BasicUser with group access can still edit grouped schedules

1. Log in as `user_a` (Tenant A).
2. Ensure `user_a` has Edit or Admin access to **Group A** via UserGroupAccess.
3. Open **Grouped_A**.
4. **Expected**: Edit is available and saves correctly.

### TC-05: BasicUser without group access cannot edit grouped schedules

1. Log in as `user_b` (Tenant B, no access to Group A).
2. Attempt to navigate to the edit URL of **Grouped_A**.
3. **Expected**: Access is denied.

### TC-06: Sysadmin and ITAdmin can edit any schedule regardless of tenant

1. Log in as `sysadmin`.
2. Open **Ungrouped_B** (Tenant B).
3. **Expected**: Edit is available.
4. Repeat with `itadmin1`.
5. **Expected**: Edit is available.

---

## Part 2 — TenantAdmin Access to Exception Types

### TC-07: TenantAdmin can access the Exception Types page for their own tenant

1. Log in as `tenantadmin_a` (Tenant A).
2. Navigate to **Exception Types** (e.g. `/ExceptionType`).
3. **Expected**: Page loads. The tenant dropdown only shows **Tenant A**. Exception types for Tenant A are listed.

### TC-08: TenantAdmin cannot see or access other tenants' exception types

1. Log in as `tenantadmin_a` (Tenant A).
2. Attempt to navigate to `/ExceptionType?tenantId={Tenant B ID}` directly.
3. **Expected**: The page loads but is **forced to show Tenant A** data, not Tenant B. The tenant dropdown does not list Tenant B.

### TC-09: TenantAdmin can create an exception type for their own tenant

1. Log in as `tenantadmin_a` (Tenant A).
2. Go to **Exception Types** > **Create**.
3. Fill in the type name. The tenant field should be pre-set to Tenant A (not editable or locked).
4. Submit.
5. **Expected**: Exception type is created under Tenant A. Success message shown. Appears in the Tenant A list.

### TC-10: TenantAdmin cannot create an exception type for another tenant (POST tamper)

1. Log in as `tenantadmin_a` (Tenant A).
2. Using browser dev tools or a tool like Postman, submit a POST to `/ExceptionType/Create` with `TenantID` set to Tenant B's ID.
3. **Expected**: The server overwrites `TenantID` with Tenant A's ID. The exception type is created under Tenant A, not Tenant B.

### TC-11: TenantAdmin can edit an exception type in their own tenant

1. Log in as `tenantadmin_a` (Tenant A).
2. Go to **Exception Types**, find a type belonging to Tenant A.
3. Click Edit, change the name, save.
4. **Expected**: Changes saved. Tenant dropdown locked to Tenant A.

### TC-12: TenantAdmin cannot edit an exception type from another tenant

1. Log in as `tenantadmin_a` (Tenant A).
2. Attempt to navigate to `/ExceptionType/Edit/{id of a Tenant B exception type}`.
3. **Expected**: Redirected to Tenant A's exception type list with an error message. No changes possible to Tenant B's data.

### TC-13: TenantAdmin can delete an exception type in their own tenant

1. Log in as `tenantadmin_a` (Tenant A).
2. Create a new exception type for Tenant A (see TC-09), then delete it.
3. **Expected**: Deletion succeeds (or soft-delete with warning if in use).

### TC-14: TenantAdmin cannot delete an exception type from another tenant (POST tamper)

1. Log in as `tenantadmin_a` (Tenant A).
2. Submit a POST to `/ExceptionType/Delete/{id}` with `tenantId` set to Tenant B's ID.
3. **Expected**: Request is denied with error. Redirected to Tenant A's list. Tenant B's exception type is unchanged.

### TC-15: BasicUser is still blocked from all Exception Type actions

1. Log in as `user_a`.
2. Navigate to `/ExceptionType`.
3. **Expected**: Redirected to Schedule index with "You do not have permission" error.

### TC-16: Sysadmin and ITAdmin retain full access to all tenants' exception types

1. Log in as `sysadmin`.
2. Navigate to `/ExceptionType`.
3. **Expected**: All tenants appear in the dropdown. Can view, create, edit and delete for any tenant.
4. Repeat with `itadmin1`.
5. **Expected**: Same full access.

---

## Quick Regression Checklist

After running the above, confirm nothing was broken:

- [ ] BasicUser can still log in and view schedules they have group access to
- [ ] TenantAdmin can still manage users within their tenant (Admin > Users)
- [ ] TenantAdmin can still manage schedule groups within their tenant
- [ ] Sysadmin and ITAdmin have unrestricted access throughout
- [ ] Creating a schedule exception still works for all roles that previously had access
