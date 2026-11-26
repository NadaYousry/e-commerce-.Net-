import js from '@eslint/js'
import globals from 'globals'
import reactHooks from 'eslint-plugin-react-hooks'
import reactRefresh from 'eslint-plugin-react-refresh'
import { defineConfig, globalIgnores } from 'eslint/config'

// ESLint flat config: JavaScript's recommended rules, the React Hooks rules (rules of hooks, effect
// dependencies, and the React Compiler checks) and the Vite Fast Refresh check.
export default defineConfig([
  globalIgnores(['dist']),
  {
    files: ['**/*.{js,jsx}'],
    extends: [
      js.configs.recommended,
      reactHooks.configs.flat.recommended,
      reactRefresh.configs.vite,
    ],
    languageOptions: {
      ecmaVersion: 'latest',
      globals: globals.browser,
      parserOptions: { ecmaFeatures: { jsx: true } },
    },
    rules: {
      // Files such as store.jsx and router.jsx export a hook next to their component on purpose.
      'react-refresh/only-export-components': ['warn', { allowConstantExport: true }],
    },
  },
])
