// Applies the saved (or system) colour theme before first paint to avoid a flash. Loaded as a same-origin script (CSP).
(function () {
  try {
    var saved = localStorage.getItem('wn.theme')
    var dark = saved ? saved === 'dark' : window.matchMedia('(prefers-color-scheme: dark)').matches
    document.documentElement.setAttribute('data-theme', dark ? 'dark' : 'light')
  } catch { document.documentElement.setAttribute("data-theme", "light") }
})()
