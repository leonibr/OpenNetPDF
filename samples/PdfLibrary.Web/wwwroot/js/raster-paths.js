(() => {
    const button = document.getElementById("raster-draw");
    const selector = document.getElementById("raster-recipe");
    const asynchronous = document.getElementById("raster-async");
    const status = document.getElementById("raster-status");
    const canvas = document.getElementById("raster-canvas");
    if (!button || !selector || !asynchronous || !status || !canvas) return;

    button.addEventListener("click", async () => {
        button.disabled = true;
        canvas.hidden = true;
        status.textContent = "Rendering selected source…";
        try {
            const url = new URL(window.location.href);
            url.search = new URLSearchParams({ handler: "Pixels", recipe: selector.value, asynchronous: String(asynchronous.checked) });
            const response = await fetch(url, { cache: "no-store" });
            if (!response.ok) throw new Error(response.status === 429 ? "Another rendering sample operation is active. Try again after it finishes." : `Rendering failed (HTTP ${response.status}).`);
            const width = Number(response.headers.get("X-Raster-Width"));
            const height = Number(response.headers.get("X-Raster-Height"));
            if (!Number.isSafeInteger(width) || !Number.isSafeInteger(height) || width < 1 || height < 1 || width > 512 || height > 512
                || response.headers.get("X-Raster-Format") !== "Rgba32StraightSrgb") throw new Error("The pixel response has invalid dimensions or format.");
            const pixels = new Uint8ClampedArray(await response.arrayBuffer());
            if (pixels.length !== width * height * 4) throw new Error("The pixel response is incomplete.");
            const context = canvas.getContext("2d");
            if (!context) throw new Error("Canvas rendering is unavailable in this browser.");
            canvas.width = width; canvas.height = height;
            context.putImageData(new ImageData(pixels, width, height), 0, 0);
            canvas.hidden = false;
            status.textContent = `${width} × ${height} pixels. This display is an observation, not an independent rendering comparison.`;
        } catch (error) {
            status.textContent = error instanceof Error ? error.message : "Rendering failed.";
        } finally {
            button.disabled = false;
        }
    });
})();
