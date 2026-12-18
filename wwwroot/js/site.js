// WaFer Global Interactions: Theme Engine & Apple Glass Toast
(function () {
    const THEME_KEY = 'wafer_theme_mode';

    function resolveTheme(mode) {
        if (mode === 'dark') return 'dark';
        if (mode === 'light') return 'light';
        return window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light';
    }

    function applyTheme(mode) {
        const effective = resolveTheme(mode);
        document.documentElement.setAttribute('data-theme', effective);
        document.querySelectorAll('[data-theme-choice]').forEach(btn => {
            btn.classList.toggle('active', btn.dataset.themeChoice === mode);
        });
    }

    const savedMode = localStorage.getItem(THEME_KEY) || 'light';
    applyTheme(savedMode);

    if (window.matchMedia) {
        window.matchMedia('(prefers-color-scheme: dark)').addEventListener('change', () => {
            const current = localStorage.getItem(THEME_KEY) || 'light';
            if (current === 'system') applyTheme('system');
        });
    }

    window.setWaferTheme = function (mode) {
        localStorage.setItem(THEME_KEY, mode);
        applyTheme(mode);
        window.showWaferToast(`Theme set to ${mode.charAt(0).toUpperCase() + mode.slice(1)}`);
    };

    window.showWaferToast = function (message) {
        let toast = document.getElementById('wafer-global-toast');
        if (!toast) {
            toast = document.createElement('div');
            toast.id = 'wafer-global-toast';
            toast.className = 'wafer-toast';
            document.body.appendChild(toast);
        }
        toast.innerHTML = `<i class="bi bi-check-circle-fill" style="color: var(--wafer-accent);"></i><span>${message}</span>`;
        requestAnimationFrame(() => toast.classList.add('show'));
        clearTimeout(toast._timer);
        toast._timer = setTimeout(() => toast.classList.remove('show'), 2600);
    };

    window.toggleWaferPassword = function (inputId, btn) {
        const input = document.getElementById(inputId);
        if (!input) return;
        const isHidden = input.type === 'password';
        input.type = isHidden ? 'text' : 'password';
        btn.textContent = isHidden ? 'Hide' : 'Show';
    };

    // Prevent Bootstrap modals from getting trapped behind .modal-backdrop
    // when placed inside animated/transformed/backdrop-filtered containers.
    document.addEventListener('show.bs.modal', function (e) {
        if (e.target && e.target.parentNode !== document.body) {
            document.body.appendChild(e.target);
        }
    });
})();
