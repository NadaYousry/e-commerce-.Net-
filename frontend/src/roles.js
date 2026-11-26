// Role names match AppRoles in Backend/ECommerce.Api/Domain/AppRoles.cs.

/** Back-office roles. The only roles an admin can create users with (customers register on the store). */
export const STAFF_ROLES = ['Admin', 'Editor']

/** What each role can do, completing the sentence "<Role> accounts have …". */
export const ROLE_ACCESS = {
  Admin: 'full access to the dashboard: products, categories, orders and users. No access to the storefront',
  Editor: 'access to the catalog and orders: products, product images, categories and order statuses. No users, revenue or storefront',
  Customer: 'access to the storefront only. They can shop and see their own orders',
}

/** Shown under the role picker when creating a staff account. */
export const ROLE_HINTS = {
  Admin: 'Admins manage everything: products, categories, orders and users.',
  Editor: 'Editors manage the catalog and orders: products, product images, categories and order statuses.',
}

/** "an admin", "an editor", "a customer". */
export function withArticle(role) {
  const name = role.toLowerCase()
  return /^[aeiou]/.test(name) ? `an ${name}` : `a ${name}`
}
