// Asks for the table and its menu while the app is still downloading. On a phone with a slow
// connection the app takes a while to arrive and start, and only then would it ask for them;
// the guest waits for both before seeing a single dish. The app picks these answers up when
// they are for the same table and language it starts in, and asks again itself otherwise.
;(function () {
  var match = /^\/menu\/([^/]+)/.exec(location.pathname)
  if (!match) return

  var supported = ['es', 'en', 'ca', 'fr']
  function pick(code) {
    var base = String(code || '').toLowerCase().split('-')[0]
    return supported.indexOf(base) >= 0 ? base : undefined
  }
  var remembered
  try { remembered = localStorage.getItem('i18nextLng') } catch (e) { remembered = null }
  var locale = pick(remembered)
  var languages = navigator.languages && navigator.languages.length ? navigator.languages : [navigator.language]
  for (var i = 0; !locale && i < languages.length; i++) locale = pick(languages[i])
  locale = locale || 'es'

  var meta = document.querySelector('meta[name="api-base-url"]')
  var base = meta ? meta.getAttribute('content') : '/api'
  var token = decodeURIComponent(match[1])

  function get(path) {
    var request = fetch(base + path, { headers: { Accept: 'application/json' } }).then(function (response) {
      if (!response.ok) throw new Error('HTTP ' + response.status)
      return response.json()
    })
    // A failure is the app's to handle: it asks again through its own client.
    request.catch(function () {})
    return request
  }

  window.__earlyMenu = {
    token:  token,
    locale: locale,
    qr:     get('/v1/qr/' + encodeURIComponent(token)),
    menu:   get('/v1/menu/public/' + encodeURIComponent(token) + '?locale=' + locale),
  }
})()
