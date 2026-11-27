export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    if (url.pathname === "/smartonlineonly") {
      url.pathname = "/smartonlineonly/";
      return Response.redirect(url.toString(), 307);
    }
    if (!url.pathname.startsWith("/smartonlineonly/")) {
      return new Response("Not found", { status: 404 });
    }
    const stripped = url.pathname.slice("/smartonlineonly".length) || "/";
    const assetUrl = new URL(url.toString());
    assetUrl.pathname = stripped;
    const res = await env.ASSETS.fetch(new Request(assetUrl.toString(), request));
    if (stripped.toLowerCase() === "/smartonlineonly.exe" && res.ok) {
      const headers = new Headers(res.headers);
      headers.set("Content-Disposition", 'attachment; filename="SmartOnlineOnly.exe"');
      headers.set("Cache-Control", "public, max-age=300");
      return new Response(res.body, { status: res.status, statusText: res.statusText, headers });
    }
    return res;
  },
};
