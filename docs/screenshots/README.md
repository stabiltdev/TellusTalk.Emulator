# Screenshots

The screenshots of the page in the repository's README, each in a light and a dark version for GitHub to choose
between. [page.http](page.http) holds the sends that fill the page for them.

To take them again:

1. Run the emulator with its default settings on port 8080:
   `dotnet run --project src/Stabilt.TellusTalk.Emulator -- --urls http://localhost:8080`.
2. Start the report receivers, one at `http://localhost:5080/` that answers `200` and one at `http://localhost:5081/`
   that answers `500`. In PowerShell:

   ```powershell
   $listener = [System.Net.HttpListener]::new(); $listener.Prefixes.Add('http://localhost:5080/'); $listener.Prefixes.Add('http://localhost:5081/'); $listener.Start(); while ($true) { $context = $listener.GetContext(); $context.Response.StatusCode = if ($context.Request.Url.Port -eq 5080) { 200 } else { 500 }; $context.Response.Close() }
   ```

3. Send the requests in `page.http`, in order.
4. Press *Send failed report* on the Parcels message, once its automatic report is in.
5. Take each screenshot with the light and with the dark colour scheme, at twice the pixel density and with the
   locale `en-GB`:
   - `overview-light.png` and `overview-dark.png`: the page at `/` in a 1280×800 window.
   - `message-light.png` and `message-dark.png`: the Parcels message in a 1280×1400 window, tall enough that the detail
     does not scroll, clipped to the details beside the phone (`.tt-info`), from their top to the end of the delivery
     reports, with 20 pixels around them.
