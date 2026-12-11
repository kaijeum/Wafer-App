// WaFer Face Verification Interactive Engine (Webcam + Biometric Scan Simulation + Selfie Upload)
(function () {
    const video = document.getElementById('faceCamera');
    const snapshotImg = document.getElementById('faceSnapshot');
    const fallbackBox = document.getElementById('faceFallback');
    const scanLine = document.getElementById('faceScanLine');
    const ringCircle = document.getElementById('faceProgressRing');
    const pctLabel = document.getElementById('verifyPercent');
    const barFill = document.getElementById('verifyBar');
    const statusTitle = document.getElementById('verifyStatusTitle');
    const statusSub = document.getElementById('verifyStatusSub');
    const pillBadge = document.getElementById('faceLiveBadge');
    const submitBtn = document.getElementById('faceSubmitBtn');
    const fileInput = document.getElementById('selfieFileInput');
    const simBtn = document.getElementById('simulateScanBtn');
    const retryCamBtn = document.getElementById('retryCameraBtn');

    if (!pctLabel || !barFill || !submitBtn) return;

    let progress = 0;
    let scanTimer = null;
    let streamRef = null;
    let isComplete = false;
    const circumference = ringCircle ? 2 * Math.PI * 124 : 0;

    if (ringCircle) {
        ringCircle.style.strokeDasharray = `${circumference}`;
        ringCircle.style.strokeDashoffset = `${circumference}`;
    }

    function updateProgress(val) {
        progress = Math.max(0, Math.min(100, Math.round(val)));
        pctLabel.textContent = `${progress}%`;
        barFill.style.width = `${progress}%`;

        if (ringCircle && circumference > 0) {
            const offset = circumference - (progress / 100) * circumference;
            ringCircle.style.strokeDashoffset = `${offset}`;
        }

        if (progress < 30) {
            if (statusTitle) statusTitle.textContent = 'Detecting face geometry...';
            if (pillBadge) pillBadge.innerHTML = '<i class="bi bi-broadcast me-1"></i> Align face in oval';
        } else if (progress < 75) {
            if (statusTitle) statusTitle.textContent = 'Analyzing liveness & lighting...';
            if (pillBadge) pillBadge.innerHTML = '<i class="bi bi-shield-check me-1"></i> Scanning landmarks...';
        } else if (progress < 100) {
            if (statusTitle) statusTitle.textContent = 'Finalizing biometric match...';
            if (pillBadge) pillBadge.innerHTML = '<i class="bi bi-stars me-1"></i> Almost done...';
        } else {
            markComplete();
        }
    }

    function markComplete() {
        if (isComplete) return;
        isComplete = true;
        clearInterval(scanTimer);

        if (scanLine) scanLine.classList.add('d-none');
        if (statusTitle) statusTitle.textContent = 'Verification Complete!';
        if (statusSub) statusSub.textContent = 'Identity matched with 100% confidence.';
        if (pillBadge) {
            pillBadge.classList.add('is-verified');
            pillBadge.innerHTML = '<i class="bi bi-check-circle-fill me-1"></i> Face Verified';
        }

        submitBtn.disabled = false;
        submitBtn.classList.add('is-ready');

        // Capture frame from live camera if active and no photo uploaded yet
        if (video && streamRef && video.readyState >= 2 && (!fileInput || !fileInput.files || !fileInput.files.length)) {
            try {
                const canvas = document.createElement('canvas');
                canvas.width = video.videoWidth || 480;
                canvas.height = video.videoHeight || 600;
                const ctx = canvas.getContext('2d');
                ctx.drawImage(video, 0, 0, canvas.width, canvas.height);
                if (snapshotImg) {
                    snapshotImg.src = canvas.toDataURL('image/jpeg', 0.9);
                    snapshotImg.classList.remove('d-none');
                    video.classList.add('d-none');
                }
            } catch (_) {
                // Ignore canvas errors on restricted browsers
            }
        }
    }

    function startScanAnimation(fastMode) {
        clearInterval(scanTimer);
        isComplete = false;
        if (scanLine) scanLine.classList.remove('d-none');
        if (pillBadge) pillBadge.classList.remove('is-verified');
        submitBtn.disabled = true;
        submitBtn.classList.remove('is-ready');

        let current = fastMode ? Math.max(progress, 22) : 0;
        updateProgress(current);

        scanTimer = setInterval(() => {
            const step = fastMode ? 12 : 4.5;
            current += step + Math.random() * 3;
            updateProgress(current);
        }, fastMode ? 75 : 110);
    }

    async function initCamera() {
        if (!navigator.mediaDevices || !navigator.mediaDevices.getUserMedia || !video) {
            showFallback();
            return;
        }
        try {
            streamRef = await navigator.mediaDevices.getUserMedia({
                video: { facingMode: 'user', width: { ideal: 640 }, height: { ideal: 800 } },
                audio: false
            });
            video.srcObject = streamRef;
            video.classList.remove('d-none');
            if (fallbackBox) fallbackBox.classList.add('d-none');
            if (snapshotImg) snapshotImg.classList.add('d-none');
            startScanAnimation(false);
        } catch (_) {
            showFallback();
        }
    }

    function showFallback() {
        if (video) video.classList.add('d-none');
        if (fallbackBox) fallbackBox.classList.remove('d-none');
        // Still run smooth verification demo progress so UI never gets stuck
        startScanAnimation(false);
    }

    if (fileInput) {
        fileInput.addEventListener('change', () => {
            const file = fileInput.files && fileInput.files[0];
            if (!file) return;
            const reader = new FileReader();
            reader.onload = (e) => {
                if (snapshotImg) {
                    snapshotImg.src = e.target.result;
                    snapshotImg.classList.remove('d-none');
                }
                if (video) video.classList.add('d-none');
                if (fallbackBox) fallbackBox.classList.add('d-none');
                startScanAnimation(true);
            };
            reader.readAsDataURL(file);
        });
    }

    if (simBtn) {
        simBtn.addEventListener('click', () => {
            if (fallbackBox && !streamRef && (!snapshotImg || snapshotImg.classList.contains('d-none'))) {
                fallbackBox.classList.remove('d-none');
            }
            startScanAnimation(true);
            if (window.showWaferToast) window.showWaferToast('Running simulated biometric face scan');
        });
    }

    if (retryCamBtn) {
        retryCamBtn.addEventListener('click', () => {
            initCamera();
        });
    }

    window.addEventListener('beforeunload', () => {
        if (streamRef) {
            streamRef.getTracks().forEach(t => t.stop());
        }
    });

    initCamera();
})();
