(() => {
    "use strict";

    const loadingElement = document.getElementById("appLoading");
    let loadingCount = 0;
    let loadingTimer;

    function showLoading() {
        if (!loadingElement) return;
        loadingCount += 1;
        window.clearTimeout(loadingTimer);
        loadingTimer = window.setTimeout(() => {
            loadingElement.classList.add("show");
            loadingElement.setAttribute("aria-hidden", "false");
        }, 120);
    }

    function hideLoading(force = false) {
        if (!loadingElement) return;
        loadingCount = force ? 0 : Math.max(loadingCount - 1, 0);
        if (loadingCount > 0) return;
        window.clearTimeout(loadingTimer);
        loadingElement.classList.remove("show");
        loadingElement.setAttribute("aria-hidden", "true");
    }

    window.appLoading = { show: showLoading, hide: hideLoading };

    document.querySelectorAll("[data-app-toast]").forEach(element => {
        bootstrap.Toast.getOrCreateInstance(element).show();
    });

    document.addEventListener("submit", event => {
        if (event.defaultPrevented || event.target.hasAttribute("data-no-loading")) return;
        window.setTimeout(() => {
            if (!event.defaultPrevented) showLoading();
        }, 0);
    });

    document.addEventListener("click", event => {
        const link = event.target.closest("a[href]");
        if (!link || event.defaultPrevented || link.hasAttribute("data-no-loading")) return;
        if (link.target === "_blank" || link.hasAttribute("download")) return;

        const url = new URL(link.href, window.location.href);
        if (url.origin !== window.location.origin || url.hash || url.protocol === "javascript:") return;
        window.setTimeout(() => {
            if (!event.defaultPrevented) showLoading();
        }, 0);
    });

    window.addEventListener("pageshow", () => hideLoading(true));

    if (window.fetch) {
        const originalFetch = window.fetch.bind(window);
        window.fetch = (...args) => {
            if (args[1]?.appNoLoading) {
                const options = { ...args[1] };
                delete options.appNoLoading;
                return originalFetch(args[0], options);
            }
            showLoading();
            return originalFetch(...args).finally(() => hideLoading());
        };
    }
})();
