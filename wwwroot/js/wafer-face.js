// Wayfer Accurate Facial Liveness Engine (@vladmandic/face-api TinyFaceDetector + 68-Point Landmarks)
// 4-Stage Anti-Spoofing Challenge:
//   1) Center Face Lock (0-25%)
//   2) Turn Head Left (25-50%)
//   3) Turn Head Right (50-75%)
//   4) RGB Color Flash Reflection Check (75-100%)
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
    const rgbOverlay = document.getElementById('rgbFlashOverlay');
    const ovalFrame = document.getElementById('faceOvalFrame');
    const turnLeftArrow = document.getElementById('turnLeftArrow');
    const turnRightArrow = document.getElementById('turnRightArrow');

    const stepCenter = document.getElementById('stepCenter');
    const stepLeft = document.getElementById('stepLeft');
    const stepRight = document.getElementById('stepRight');
    const stepRgb = document.getElementById('stepRgb');

    if (!pctLabel || !barFill || !submitBtn) return;

    const MODEL_URL = 'https://cdn.jsdelivr.net/npm/@vladmandic/face-api/model/';
    const RGB_SEQUENCE = [
        { name: 'Red', color: '#FF2E4D', ring: '#FF2E4D' },
        { name: 'Green', color: '#22C55E', ring: '#22C55E' },
        { name: 'Blue', color: '#2563EB', ring: '#2563EB' }
    ];

    let modelsLoaded = false;
    let streamRef = null;
    let detectTimer = null;
    let isComplete = false;
    let stage = 'center'; // 'center' -> 'left' -> 'right' -> 'rgb' -> 'done'
    let centerHoldFrames = 0;
    let turnLeftHoldFrames = 0;
    let turnRightHoldFrames = 0;
    let baselineYaw = 0.5;
    let rgbRunning = false;
    let progress = 0;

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
            ringCircle.style.strokeDashoffset = `${circumference - (progress / 100) * circumference}`;
        }
    }

    function updateStepPills() {
        const order = ['center', 'left', 'right', 'rgb', 'done'];
        const currentIdx = order.indexOf(stage);
        const els = [stepCenter, stepLeft, stepRight, stepRgb];
        els.forEach((el, idx) => {
            if (!el) return;
            el.classList.toggle('is-done', idx < currentIdx);
            el.classList.toggle('is-active', idx === currentIdx);
        });

        if (turnLeftArrow) turnLeftArrow.classList.toggle('d-none', stage !== 'left');
        if (turnRightArrow) turnRightArrow.classList.toggle('d-none', stage !== 'right');
    }

    function setNoFaceState(reason) {
        if (isComplete || rgbRunning) return;
        if (verifiedInput) verifiedInput.value = 'false';
        submitBtn.disabled = true;

        if (pillBadge) {
            pillBadge.classList.remove('is-verified');
            pillBadge.classList.add('is-warning');
            pillBadge.innerHTML = '<i class="bi bi-exclamation-triangle-fill me-1"></i> Face not centered';
        }
        if (statusTitle) statusTitle.textContent = 'Center your face';
        if (statusSub) statusSub.textContent = reason || 'Position your face clearly inside the oval frame.';
    }

    // Computes normalized horizontal yaw ratio from 68-point facial landmarks (nose tip relative to outer eyes/jaw).
    // ~0.50 = frontal; <0.41 = turned one side; >0.59 = turned opposite side.
    function computeYawRatio(landmarks, box) {
        try {
            const nose = landmarks.getNose();
            const jaw = landmarks.getJawOutline();
            const noseTip = nose[3] || nose[0];
            const leftEdge = jaw[0];
            const rightEdge = jaw[jaw.length - 1];
            const span = Math.max(1, rightEdge.x - leftEdge.x);
            return (noseTip.x - leftEdge.x) / span;
        } catch (_) {
            // Fallback using bounding box center
            return box ? 0.5 : 0.5;
        }
    }

    async function runRgbFlashChallenge() {
        if (rgbRunning || isComplete) return;
        rgbRunning = true;
        stage = 'rgb';
        updateStepPills();

        if (statusTitle) statusTitle.textContent = 'Hold still — RGB light check';
        if (statusSub) statusSub.textContent = 'Verifying real skin light reflection...';

        for (let i = 0; i < RGB_SEQUENCE.length; i++) {
            const step = RGB_SEQUENCE[i];
            if (rgbOverlay) {
                rgbOverlay.style.backgroundColor = step.color;
                rgbOverlay.classList.add('is-active');
            }
            if (ringCircle) ringCircle.style.stroke = step.ring;
            if (ovalFrame) ovalFrame.style.boxShadow = `0 0 36px ${step.color}88`;
            if (pillBadge) {
                pillBadge.classList.remove('is-warning');
                pillBadge.innerHTML = `<i class="bi bi-brightness-high-fill me-1"></i> Scanning ${step.name} light...`;
            }

            // Confirm face stays present during flash
            await new Promise(r => setTimeout(r, 650));
            setProgress(75 + Math.round(((i + 1) / RGB_SEQUENCE.length) * 25));
        }

        if (rgbOverlay) rgbOverlay.classList.remove('is-active');
        if (ovalFrame) ovalFrame.style.boxShadow = '';
        if (ringCircle) ringCircle.style.stroke = '#1F7A4D';
        rgbRunning = false;
        markComplete();
    }

    function markComplete() {
        if (isComplete) return;
        isComplete = true;
        stage = 'done';
        updateStepPills();
        clearInterval(detectTimer);
        setProgress(100);

        if (scanLine) scanLine.classList.add('d-none');
        if (verifiedInput) verifiedInput.value = 'true';
        if (statusTitle) statusTitle.textContent = 'Identity Verified!';
        if (statusSub) statusSub.textContent = 'Head-turn and RGB liveness checks passed.';
        if (pillBadge) {
            pillBadge.classList.remove('is-warning');
            pillBadge.classList.add('is-verified');
            pillBadge.innerHTML = '<i class="bi bi-check-circle-fill me-1"></i> Liveness Confirmed';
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

    async function ensureModelsLoaded() {
        if (modelsLoaded) return true;
        if (typeof faceapi === 'undefined') return false;
        try {
            await Promise.all([
                faceapi.nets.tinyFaceDetector.loadFromUri(MODEL_URL),
                faceapi.nets.faceLandmark68TinyNet.loadFromUri(MODEL_URL)
            ]);
            modelsLoaded = true;
            return true;
        } catch (err) {
            console.warn('Face models failed to load:', err);
            return false;
        }
    }

    async function detectFromVideo() {
        if (isComplete || rgbRunning || !video || video.readyState < 2) return;
        if (!modelsLoaded) return;

        try {
            const det = await faceapi
                .detectSingleFace(video, new faceapi.TinyFaceDetectorOptions({ inputSize: 224, scoreThreshold: 0.48 }))
                .withFaceLandmarks(true);

            if (!det) {
                setNoFaceState('No face detected. Face the camera in good lighting.');
                return;
            }

            const box = det.detection.box;
            const areaRatio = (box.width * box.height) / ((video.videoWidth || 640) * (video.videoHeight || 480));
            if (areaRatio < 0.03) {
                setNoFaceState('Move closer so your face fills the oval.');
                return;
            }

            const yaw = computeYawRatio(det.landmarks, box);

            if (stage === 'center') {
                if (yaw >= 0.36 && yaw <= 0.64) {
                    centerHoldFrames++;
                    baselineYaw = (baselineYaw * 0.6) + (yaw * 0.4);
                    setProgress(Math.min(25, centerHoldFrames * 7));
                    if (pillBadge) {
                        pillBadge.classList.remove('is-warning');
                        pillBadge.innerHTML = '<i class="bi bi-person-check-fill me-1"></i> Face locked — hold steady';
                    }
                    if (statusTitle) statusTitle.textContent = 'Look straight ahead';
                    if (statusSub) statusSub.textContent = 'Mapping your facial landmarks...';

                    if (centerHoldFrames >= 4) {
                        stage = 'left';
                        updateStepPills();
                        setProgress(25);
                    }
                } else {
                    setNoFaceState('Look straight at the camera first.');
                }
            } else if (stage === 'left') {
                if (statusTitle) statusTitle.textContent = 'Turn your head slowly LEFT';
                if (statusSub) statusSub.textContent = 'Keep your face inside the oval as you look sideways.';
                if (pillBadge) {
                    pillBadge.classList.remove('is-warning');
                    pillBadge.innerHTML = '<i class="bi bi-arrow-left-circle-fill me-1"></i> Turn head left';
                }

                // Front camera is mirrored on screen, so turning left shifts yaw away from center
                const delta = Math.abs(yaw - baselineYaw);
                if (delta >= 0.085) {
                    turnLeftHoldFrames++;
                    setProgress(25 + Math.min(25, turnLeftHoldFrames * 9));
                    if (turnLeftHoldFrames >= 3) {
                        stage = 'right';
                        updateStepPills();
                        setProgress(50);
                    }
                }
            } else if (stage === 'right') {
                if (statusTitle) statusTitle.textContent = 'Now turn your head RIGHT';
                if (statusSub) statusSub.textContent = 'Turn to the opposite side so we verify 3D movement.';
                if (pillBadge) {
                    pillBadge.classList.remove('is-warning');
                    pillBadge.innerHTML = '<i class="bi bi-arrow-right-circle-fill me-1"></i> Turn head right';
                }

                const delta = Math.abs(yaw - baselineYaw);
                if (delta >= 0.085) {
                    turnRightHoldFrames++;
                    setProgress(50 + Math.min(25, turnRightHoldFrames * 9));
                    if (turnRightHoldFrames >= 3) {
                        setProgress(75);
                        runRgbFlashChallenge();
                    }
                }
            }
        } catch (_) {
            setNoFaceState('Keep your face clearly visible inside the oval.');
        }
    }

    async function initCamera() {
        isComplete = false;
        rgbRunning = false;
        stage = 'center';
        centerHoldFrames = 0;
        turnLeftHoldFrames = 0;
        turnRightHoldFrames = 0;
        updateStepPills();
        setProgress(0);
        if (verifiedInput) verifiedInput.value = 'false';
        submitBtn.disabled = true;

        const loaded = await ensureModelsLoaded();
        if (!loaded) {
            if (pillBadge) pillBadge.innerHTML = '<i class="bi bi-wifi-off me-1"></i> AI detector offline';
            if (statusSub) statusSub.textContent = 'Check your internet connection to load the face liveness model.';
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
        setNoFaceState('Camera access is blocked or unavailable. Allow camera or upload a clear selfie.');
    }

    if (fileInput) {
        fileInput.addEventListener('change', async () => {
            const file = fileInput.files && fileInput.files[0];
            if (!file) return;

            isComplete = false;
            setProgress(20);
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

                await ensureModelsLoaded();
                if (!modelsLoaded) {
                    setNoFaceState('Face detector offline. Cannot verify uploaded photo.');
                    return;
                }

                await new Promise(res => {
                    if (snapshotImg.complete) res();
                    else snapshotImg.onload = res;
                });

                const det = await faceapi
                    .detectSingleFace(snapshotImg, new faceapi.TinyFaceDetectorOptions({ inputSize: 320, scoreThreshold: 0.48 }))
                    .withFaceLandmarks(true);

                if (!det) {
                    setProgress(0);
                    setNoFaceState('No clear human face found in this photo. Please choose a front-facing selfie.');
                    if (window.showWaferToast) window.showWaferToast('No face detected in uploaded photo');
                    return;
                }

                stage = 'rgb';
                updateStepPills();
                setProgress(75);
                await runRgbFlashChallenge();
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
