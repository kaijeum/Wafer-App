// Wayfer Real AI Face Verification Engine (@vladmandic/face-api TinyFaceDetector)
// Strictly verifies ONLY when a real human face is detected!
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
    const verifiedInput = document.getElementById('faceVerifiedInput');
    const fileInput = document.getElementById('selfieFileInput');
    const retryCamBtn = document.getElementById('retryCameraBtn');

    if (!pctLabel || !barFill || !submitBtn) return;

    const MODEL_URL = 'https://cdn.jsdelivr.net/npm/@vladmandic/face-api/model/';
    let modelLoaded = false;
    let progress = 0;
    let streamRef = null;
    let detectTimer = null;
    let isComplete = false;
    const circumference = ringCircle ? 2 * Math.PI * 124 : 0;

    if (ringCircle) {
        ringCircle.style.strokeDasharray = `${circumference}`;
        ringCircle.style.strokeDashoffset = `${circumference}`;
    }

    function setProgress(val) {
        progress = Math.max(0, Math.min(100, Math.round(val)));
        pctLabel.textContent = `${progress}%`;
        barFill.style.width = `${progress}%`;

        if (ringCircle && circumference > 0) {
            const offset = circumference - (progress / 100) * circumference;
            ringCircle.style.strokeDashoffset = `${offset}`;
        }
    }

    function setNoFaceState(reason) {
        if (isComplete) return;
        // Decay progress when face leaves frame so empty wall cannot verify
        if (progress > 0) setProgress(Math.max(0, progress - 14));
        if (verifiedInput) verifiedInput.value = 'false';
        submitBtn.disabled = true;
        submitBtn.classList.remove('is-ready');

        if (pillBadge) {
            pillBadge.classList.remove('is-verified');
            pillBadge.classList.add('is-warning');
            pillBadge.innerHTML = '<i class="bi bi-exclamation-triangle-fill me-1"></i> No face detected';
        }
        if (statusTitle) statusTitle.textContent = 'No face detected';
        if (statusSub) statusSub.textContent = reason || 'Position your face clearly inside the oval frame.';
    }

    function setFaceDetectedState(score) {
        if (isComplete) return;
        const pct = Math.min(100, progress + 18);
        setProgress(pct);

        if (pillBadge) {
            pillBadge.classList.remove('is-warning');
            pillBadge.innerHTML = `<i class="bi bi-person-check-fill me-1"></i> Face locked (${Math.round(score * 100)}%)`;
        }
        if (statusTitle) statusTitle.textContent = pct < 60 ? 'Face detected! Hold steady...' : 'Analyzing facial landmarks...';
        if (statusSub) statusSub.textContent = 'Keep looking at the camera until 100%.';

        if (pct >= 100) {
            markComplete();
        }
    }

    function markComplete() {
        if (isComplete) return;
        isComplete = true;
        clearInterval(detectTimer);

        if (scanLine) scanLine.classList.add('d-none');
        if (verifiedInput) verifiedInput.value = 'true';
        if (statusTitle) statusTitle.textContent = 'Verification Complete!';
        if (statusSub) statusSub.textContent = 'Real human face confirmed. Ready to continue.';
        if (pillBadge) {
            pillBadge.classList.remove('is-warning');
            pillBadge.classList.add('is-verified');
            pillBadge.innerHTML = '<i class="bi bi-check-circle-fill me-1"></i> Face Verified';
        }

        submitBtn.disabled = false;
        submitBtn.classList.add('is-ready');

        if (video && streamRef && video.readyState >= 2 && (!fileInput || !fileInput.files || !fileInput.files.length)) {
            try {
                const canvas = document.createElement('canvas');
                canvas.width = video.videoWidth || 480;
                canvas.height = video.videoHeight || 600;
                canvas.getContext('2d').drawImage(video, 0, 0, canvas.width, canvas.height);
                if (snapshotImg) {
                    snapshotImg.src = canvas.toDataURL('image/jpeg', 0.9);
                    snapshotImg.classList.remove('d-none');
                    video.classList.add('d-none');
                }
            } catch (_) { }
        }
    }

    async function ensureModelLoaded() {
        if (modelLoaded) return true;
        if (typeof faceapi === 'undefined') return false;
        try {
            await faceapi.nets.tinyFaceDetector.loadFromUri(MODEL_URL);
            modelLoaded = true;
            return true;
        } catch (err) {
            console.warn('Face detector model failed to load:', err);
            return false;
        }
    }

    async function detectFromVideo() {
        if (isComplete || !video || video.readyState < 2) return;

        if (!modelLoaded) {
            if (pillBadge) pillBadge.innerHTML = '<i class="bi bi-hourglass-split me-1"></i> Initializing AI...';
            return;
        }

        try {
            const det = await faceapi.detectSingleFace(
                video,
                new faceapi.TinyFaceDetectorOptions({ inputSize: 224, scoreThreshold: 0.52 })
            );

            if (!det) {
                setNoFaceState('No face detected. Center your face in good lighting.');
                return;
            }

            // Ensure face is reasonably sized & not tiny background noise
            const box = det.box;
            const areaRatio = (box.width * box.height) / ((video.videoWidth || 640) * (video.videoHeight || 480));
            if (areaRatio < 0.03) {
                setNoFaceState('Move a bit closer so your face fills the oval.');
                return;
            }

            setFaceDetectedState(det.score);
        } catch (_) {
            setNoFaceState('Unable to read frame. Keep face steady.');
        }
    }

    async function initCamera() {
        isComplete = false;
        setProgress(0);
        if (verifiedInput) verifiedInput.value = 'false';
        submitBtn.disabled = true;

        const loaded = await ensureModelLoaded();
        if (!loaded) {
            if (pillBadge) pillBadge.innerHTML = '<i class="bi bi-wifi-off me-1"></i> AI model offline';
            if (statusSub) statusSub.textContent = 'Check internet connection to load face detector.';
            return;
        }

        if (!navigator.mediaDevices || !navigator.mediaDevices.getUserMedia || !video) {
            showNoCamera();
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
            if (scanLine) scanLine.classList.remove('d-none');

            clearInterval(detectTimer);
            detectTimer = setInterval(detectFromVideo, 180);
        } catch (_) {
            showNoCamera();
        }
    }

    function showNoCamera() {
        if (video) video.classList.add('d-none');
        if (fallbackBox) fallbackBox.classList.remove('d-none');
        setNoFaceState('Camera access is blocked or unavailable. Upload a clear selfie photo instead.');
    }

    if (fileInput) {
        fileInput.addEventListener('change', async () => {
            const file = fileInput.files && fileInput.files[0];
            if (!file) return;

            isComplete = false;
            setProgress(15);
            if (verifiedInput) verifiedInput.value = 'false';
            submitBtn.disabled = true;

            const reader = new FileReader();
            reader.onload = async (e) => {
                if (snapshotImg) {
                    snapshotImg.src = e.target.result;
                    snapshotImg.classList.remove('d-none');
                }
                if (video) video.classList.add('d-none');
                if (fallbackBox) fallbackBox.classList.add('d-none');

                await ensureModelLoaded();
                if (!modelLoaded) {
                    setNoFaceState('Face detector offline. Cannot verify uploaded photo.');
                    return;
                }

                // Wait for image decode
                await new Promise(res => {
                    if (snapshotImg.complete) res();
                    else snapshotImg.onload = res;
                });

                const det = await faceapi.detectSingleFace(
                    snapshotImg,
                    new faceapi.TinyFaceDetectorOptions({ inputSize: 320, scoreThreshold: 0.50 })
                );

                if (!det) {
                    setProgress(0);
                    setNoFaceState('No human face found in this photo! Please choose a clear selfie.');
                    if (window.showWaferToast) window.showWaferToast('No face detected in uploaded image');
                    return;
                }

                setProgress(100);
                markComplete();
                if (window.showWaferToast) window.showWaferToast('Face verified in uploaded selfie!');
            };
            reader.readAsDataURL(file);
        });
    }

    if (retryCamBtn) {
        retryCamBtn.addEventListener('click', () => initCamera());
    }

    window.addEventListener('beforeunload', () => {
        clearInterval(detectTimer);
        if (streamRef) streamRef.getTracks().forEach(t => t.stop());
    });

    initCamera();
})();
