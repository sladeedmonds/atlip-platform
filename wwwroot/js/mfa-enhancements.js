// MFA Enhancement Features: Notifications and Countdown Timer

class MFAEnhancement {
    constructor() {
        this.countdownInterval = null;
        this.countdownEndTime = null;
        this.notificationPermission = false;
        this.init();
    }

    init() {
        this.requestNotificationPermission();
    }

    // Request browser notification permissions
    async requestNotificationPermission() {
        if (!('Notification' in window)) {
            console.warn('This browser does not support desktop notifications');
            return;
        }

        if (Notification.permission === 'granted') {
            this.notificationPermission = true;
        } else if (Notification.permission !== 'denied') {
            try {
                const permission = await Notification.requestPermission();
                this.notificationPermission = permission === 'granted';
            } catch (error) {
                console.error('Error requesting notification permission:', error);
            }
        }
    }

    // Show browser notification
    showNotification(title, message, type = 'info') {
        if (!this.notificationPermission || !('Notification' in window)) {
            console.log('Notifications not available or not permitted');
            return;
        }

        const icon = type === 'success' ? '✅' : 
                     type === 'error' ? '❌' : 
                     type === 'warning' ? '⏰' : '📱';

        const notification = new Notification(title, {
            body: message,
            icon: '/favicon.ico',
            badge: '/favicon.ico',
            tag: 'mfa-notification',
            requireInteraction: type !== 'info',
            silent: false
        });

        // Auto-close notification after 5 seconds (except for important ones)
        if (type === 'info') {
            setTimeout(() => notification.close(), 5000);
        }

        notification.onclick = () => {
            window.focus();
            notification.close();
        };
    }

    // Start countdown timer
    startCountdown(durationSeconds = 60, onComplete = null) {
        this.stopCountdown(); // Clear any existing countdown

        this.countdownEndTime = new Date().getTime() + (durationSeconds * 1000);
        
        const timerElement = document.getElementById('mfa-countdown-timer');
        const progressBar = document.getElementById('mfa-countdown-progress');
        const timeRemaining = document.getElementById('mfa-time-remaining');

        if (!timerElement) {
            console.warn('Countdown timer element not found');
            return;
        }

        timerElement.classList.remove('d-none');

        this.countdownInterval = setInterval(() => {
            const now = new Date().getTime();
            const distance = this.countdownEndTime - now;

            if (distance < 0) {
                this.stopCountdown();
                if (onComplete) onComplete();
                return;
            }

            const seconds = Math.floor(distance / 1000);
            const percentage = (seconds / durationSeconds) * 100;

            if (timeRemaining) {
                timeRemaining.textContent = `${seconds}s`;
            }

            if (progressBar) {
                progressBar.style.width = percentage + '%';
                progressBar.setAttribute('aria-valuenow', percentage);

                // Change color to warning when < 10 seconds
                if (seconds < 10) {
                    progressBar.classList.remove('bg-primary', 'bg-success');
                    progressBar.classList.add('bg-warning');
                } else if (seconds < 30) {
                    progressBar.classList.remove('bg-success', 'bg-warning');
                    progressBar.classList.add('bg-primary');
                } else {
                    progressBar.classList.remove('bg-primary', 'bg-warning');
                    progressBar.classList.add('bg-success');
                }
            }
        }, 100); // Update every 100ms for smooth animation
    }

    // Stop countdown timer
    stopCountdown() {
        if (this.countdownInterval) {
            clearInterval(this.countdownInterval);
            this.countdownInterval = null;
        }

        const timerElement = document.getElementById('mfa-countdown-timer');
        if (timerElement) {
            timerElement.classList.add('d-none');
        }
    }

    // Handle MFA push sent event
    onMfaPushSent(userPrincipalName) {
        this.showNotification(
            'Identity Verification Request Sent',
            `Verification request sent to ${userPrincipalName}. Ask the caller to check their Microsoft Authenticator app.`,
            'info'
        );
        
        this.startCountdown(60, () => {
            this.showNotification(
                'Verification Timeout',
                'No response received from caller.',
                'warning'
            );
        });
    }

    // Handle MFA approved event
    onMfaApproved(userPrincipalName) {
        this.stopCountdown();
        this.showNotification(
            'Identity Verified ✓',
            `${userPrincipalName} approved the verification request. You may proceed with the call.`,
            'success'
        );
    }

    // Handle MFA denied event
    onMfaDenied(userPrincipalName) {
        this.stopCountdown();
        this.showNotification(
            'Verification Denied',
            `${userPrincipalName} rejected the verification request. Do NOT share sensitive information.`,
            'error'
        );
    }

    // Handle MFA timeout event
    onMfaTimeout(userPrincipalName) {
        this.stopCountdown();
        this.showNotification(
            'Verification Timeout',
            `${userPrincipalName} did not respond to the verification request. Ask them to check their device.`,
            'warning'
        );
    }
}

// Initialize MFA Enhancement immediately so it's available for inline scripts
const mfaEnhancement = new MFAEnhancement();
