// Keep these rules in sync with Backend/ECommerce.Api/Common/ValidationRules.cs
// and the DataAnnotations on the request models.
import { STAFF_ROLES } from './roles'

const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/
const PHONE_PATTERN = /^\+?\d[\d\s-]{6,19}$/
// 12–19 digits, optionally grouped by single spaces or dashes. Same as ValidationRules.CardNumberPattern. regex
const CARD_NUMBER_PATTERN = /^(?:\d[ -]?){11,18}\d$/

export const PASSWORD_RULES = [
  { label: 'At least 8 characters', test: (value) => value.length >= 8 },
  { label: 'An uppercase letter', test: (value) => /[A-Z]/.test(value) },
  { label: 'A lowercase letter', test: (value) => /[a-z]/.test(value) },
  { label: 'A number', test: (value) => /\d/.test(value) },
  { label: 'A symbol (e.g. ! @ # $)', test: (value) => /[^a-zA-Z0-9]/.test(value) },
]

function checkText(value, label, { min = 1, max, required = true } = {}) {
  const trimmed = value.trim()
  if (!trimmed) {
    return required ? `${label} is required.` : undefined
  }
  if (trimmed.length < min) {
    return `${label} must be at least ${min} characters.`
  }
  if (max && trimmed.length > max) {
    return `${label} must be ${max} characters or fewer.`
  }
  return undefined
}

function checkEmail(value) {
  if (!value.trim()) {
    return 'Email is required.'
  }
  if (!EMAIL_PATTERN.test(value.trim())) {
    return 'Enter a valid email address, e.g. name@example.com.'
  }
  if (value.trim().length > 256) {
    return 'Email must be 256 characters or fewer.'
  }
  return undefined
}

function compact(errors) {
  return Object.fromEntries(Object.entries(errors).filter(([, message]) => message))
}

export function validateLogin(values) {
  return compact({
    email: checkEmail(values.email),
    password: values.password ? undefined : 'Password is required.',
  })
}

function checkNewPassword(value) {
  const missingRules = PASSWORD_RULES.filter((rule) => !rule.test(value))

  if (!value) {
    return 'Password is required.'
  }
  if (value.length > 100) {
    return 'Password must be 100 characters or fewer.'
  }
  if (missingRules.length > 0) {
    return `Password needs: ${missingRules.map((rule) => rule.label.toLowerCase()).join(', ')}.`
  }
  return undefined
}

export function validateRegister(values) {
  const password = checkNewPassword(values.password)

  let confirmPassword
  if (!values.confirmPassword) {
    confirmPassword = 'Please confirm your password.'
  } else if (values.confirmPassword !== values.password) {
    confirmPassword = 'Passwords do not match.'
  }

  return compact({
    displayName: checkText(values.displayName, 'Display name', { min: 2, max: 60 }),
    email: checkEmail(values.email),
    password,
    confirmPassword,
  })
}

function checkConfirmation(confirmation, password) {
  if (!confirmation) {
    return 'Please confirm your password.'
  }
  return confirmation !== password ? 'Passwords do not match.' : undefined
}

// Mirrors AcceptInvitationRequest in Backend/ECommerce.Api/Features/Auth/AuthService.cs (the invitation link).
export function validateSetPassword(values) {
  return compact({
    newPassword: checkNewPassword(values.newPassword),
    confirmPassword: checkConfirmation(values.confirmPassword, values.newPassword),
  })
}

// Mirrors ChangePasswordRequest (replacing a temporary password after signing in).
export function validateChangePassword(values) {
  let newPassword = checkNewPassword(values.newPassword)
  if (!newPassword && values.newPassword === values.currentPassword) {
    newPassword = 'Choose a password that’s different from your current one.'
  }

  return compact({
    currentPassword: values.currentPassword ? undefined : 'Enter the temporary password you signed in with.',
    newPassword,
    confirmPassword: checkConfirmation(values.confirmPassword, values.newPassword),
  })
}

// Mirrors CreateUserRequest in Backend/ECommerce.Api/Features/Admin/UserManagementService.cs.
// Only staff roles (Admin, Editor): customers register themselves. The API re-checks against the database.
export function validateNewUser(values) {
  let role
  if (!values.role) {
    role = 'Choose a role.'
  } else if (!STAFF_ROLES.includes(values.role)) {
    role = 'Choose Admin or Editor. Customers create their own accounts by registering on the store.'
  }

  return compact({
    displayName: checkText(values.displayName, 'Name', { min: 2, max: 60 }),
    email: checkEmail(values.email),
    password: checkNewPassword(values.password),
    role,
  })
}

// Mirrors UpdateUserRequest.
export function validateUserDetails(values) {
  return compact({
    // The email is shown read-only (it can't be changed), so only the name is checked.
    displayName: checkText(values.displayName, 'Name', { min: 2, max: 60 }),
  })
}

// Mirrors ProductUpsertRequest in Backend/ECommerce.Api/Controllers/AdminProductsController.cs.
export function validateProduct(values) {
  let price
  const priceText = String(values.price).trim()
  if (!priceText) {
    price = 'Price is required.'
  } else if (!/^\d+(\.\d{1,2})?$/.test(priceText)) {
    price = 'Enter a price like 1250 or 1250.50 (up to 2 decimals).'
  } else if (Number(priceText) < 0.01 || Number(priceText) > 1_000_000) {
    price = 'Price must be between 0.01 and 1,000,000.'
  }

  let stockQuantity
  const stockText = String(values.stockQuantity).trim()
  if (!stockText) {
    stockQuantity = 'Stock is required.'
  } else if (!/^\d+$/.test(stockText) || Number(stockText) > 100_000) {
    stockQuantity = 'Stock must be a whole number between 0 and 100,000.'
  }

  // Mirrors ProductPricing.Validate in the backend (which has the final say).
  let discountValue
  const discountText = String(values.discountValue).trim()
  if (values.discountType !== 'none') {
    if (!discountText) {
      discountValue = 'Enter the discount value.'
    } else if (!/^\d+(\.\d{1,2})?$/.test(discountText)) {
      discountValue = 'Enter a number with up to 2 decimals.'
    } else if (values.discountType === 'percent' && (Number(discountText) < 1 || Number(discountText) > 90)) {
      discountValue = 'Percentage must be between 1 and 90.'
    } else if (values.discountType === 'amount' && !price && (Number(discountText) <= 0 || Number(discountText) >= Number(priceText))) {
      discountValue = 'Amount must be greater than 0 and less than the price.'
    }
  }

  return compact({
    name: checkText(values.name, 'Name', { min: 2, max: 200 }),
    description: checkText(values.description, 'Description', { min: 10, max: 2000 }),
    categoryId: values.categoryId ? undefined : 'Choose a category.',
    price,
    stockQuantity,
    discountValue,
  })
}

// Mirrors CategoryUpsertRequest in Backend/ECommerce.Api/Controllers/CategoriesController.cs.
export function validateCategory(values) {
  return compact({
    name: checkText(values.name, 'Name', { min: 2, max: 100 }),
    description: checkText(values.description, 'Description', { max: 500, required: false }),
  })
}

// Same price formula as the backend's ProductPricing, used only for the live admin preview.
export function previewFinalPrice(price, discountType, discountValue) {
  const base = Number(price)
  const value = Number(discountValue)
  if (!Number.isFinite(base) || base <= 0) {
    return null
  }
  if (discountType === 'percent' && value > 0) {
    return Math.round(base * (100 - value)) / 100
  }
  if (discountType === 'amount' && value > 0) {
    return Math.max(0, base - value)
  }
  return base
}

export function validateCheckout(values) {
  let phoneNumber
  if (!values.phoneNumber.trim()) {
    phoneNumber = 'Phone number is required.'
  } else if (!PHONE_PATTERN.test(values.phoneNumber.trim())) {
    phoneNumber = 'Enter a valid phone number (7–20 digits, optional leading +).'
  }

  return compact({
    fullName: checkText(values.fullName, 'Full name', { min: 3, max: 100 }),
    phoneNumber,
    countryCode: values.countryCode ? undefined : 'Choose a delivery country.',
    city: checkText(values.city, 'City', { min: 2, max: 100 }),
    streetAddress: checkText(values.streetAddress, 'Street address', { min: 3, max: 200 }),
    buildingApartmentDetails: checkText(values.buildingApartmentDetails, 'Building / apartment', { max: 100, required: false }),
    ...(values.paymentMethod === 'MockCard' ? validateCard(values) : {}),
  })
}

// Same checksum the server (CardValidator) applies; real card numbers always pass it.
function passesLuhn(digits) {
  let sum = 0
  let double = false
  for (let i = digits.length - 1; i >= 0; i--) {
    let digit = Number(digits[i])
    if (double) {
      digit *= 2
      if (digit > 9) digit -= 9
    }
    sum += digit
    double = !double
  }
  return sum % 10 === 0
}

// Mirrors CardDetailsRequest / CardValidator in Backend/ECommerce.Api/Features/Checkout/CardDetails.cs.
export function validateCard(values) {
  const number = values.cardNumber
  let cardNumber
  if (!number) {
    cardNumber = 'Card number is required.'
  } else if (!CARD_NUMBER_PATTERN.test(number) || !passesLuhn(number.replace(/[ -]/g, ''))) {
    cardNumber = 'Enter a valid card number.'
  }

  let cardExpiry
  const match = values.cardExpiry.match(/^(\d{2})\/(\d{2})$/)
  if (!values.cardExpiry) {
    cardExpiry = 'Expiry date is required.'
  } else if (!match || Number(match[1]) < 1 || Number(match[1]) > 12) {
    cardExpiry = 'Use the format MM/YY.'
  } else {
    // Valid through the last day of the expiry month.
    const endOfMonth = new Date(2000 + Number(match[2]), Number(match[1]), 1)
    if (endOfMonth <= new Date()) {
      cardExpiry = 'This card has expired.'
    }
  }

  return compact({
    cardNumber,
    cardName: checkText(values.cardName, 'Name on card', { min: 2, max: 100 }),
    cardExpiry,
    cardCvc: /^\d{3,4}$/.test(values.cardCvc) ? undefined : 'Enter the 3 or 4 digit code.',
  })
}
