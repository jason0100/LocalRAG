document.addEventListener('DOMContentLoaded', () => {
    const fileInput = document.getElementById('fileInput');
    const fileList = document.getElementById('fileList');
    const submitUpload = document.getElementById('submitUpload');
    const uploadForm = document.getElementById('uploadForm');
    const uploadStatus = document.getElementById('uploadStatus');

    const questionInput = document.getElementById('questionInput');
    const sendBtn = document.getElementById('sendBtn');
    const chatHistory = document.getElementById('chatHistory');

    // Handle File Selection
    fileInput.addEventListener('change', () => {
        fileList.innerHTML = '';
        if (fileInput.files.length > 0) {
            Array.from(fileInput.files).forEach(file => {
                const div = document.createElement('div');
                div.className = 'file-item';
                div.innerHTML = `<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M13 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V9z"></path><polyline points="13 2 13 9 20 9"></polyline></svg> ${file.name}`;
                fileList.appendChild(div);
            });
            submitUpload.disabled = false;
        } else {
            submitUpload.disabled = true;
        }
    });

    // Handle File Upload
    uploadForm.addEventListener('submit', async (e) => {
        e.preventDefault();
        
        if (fileInput.files.length === 0) return;

        submitUpload.disabled = true;
        submitUpload.textContent = '處理中...';
        uploadStatus.textContent = '';
        uploadStatus.style.color = '#e2e8f0';

        const formData = new FormData();
        Array.from(fileInput.files).forEach(file => {
            formData.append('files', file);
        });

        try {
            const response = await fetch('/api/upload', {
                method: 'POST',
                body: formData
            });

            const result = await response.json();

            if (response.ok) {
                uploadStatus.textContent = "✅ " + result.message;
                uploadStatus.style.color = '#34d399';
                fileInput.value = '';
                fileList.innerHTML = '';
            } else {
                uploadStatus.textContent = "❌ 發生錯誤: " + (result.detail || '上傳失敗');
                uploadStatus.style.color = '#f87171';
                submitUpload.disabled = false;
            }
        } catch (error) {
            uploadStatus.textContent = "❌ " + error.message;
            uploadStatus.style.color = '#f87171';
            submitUpload.disabled = false;
        } finally {
            submitUpload.textContent = '上傳並索引';
        }
    });

    // Handle Chat
    const addMessage = (text, isUser = false, context = '') => {
        const msgDiv = document.createElement('div');
        msgDiv.className = `message ${isUser ? 'user-message' : 'ai-message'}`;

        let innerHTML = `
            <div class="avatar">${isUser ? 'U' : 'AI'}</div>
            <div class="bubble">
                ${text.replace(/\n/g, '<br>')}
        `;

        if (!isUser && context) {
            innerHTML += `
                <div class="context-box">
                    <strong>參考來源段落:</strong><br/>
                    ${context.substring(0, 150).replace(/\n/g, ' ')}${context.length > 150 ? '...' : ''}
                </div>
            `;
        }

        innerHTML += `</div>`;
        msgDiv.innerHTML = innerHTML;
        chatHistory.appendChild(msgDiv);
        chatHistory.scrollTop = chatHistory.scrollHeight;
    };

    const sendQuestion = async () => {
        const question = questionInput.value.trim();
        if (!question) return;

        // Add user message
        addMessage(question, true);
        questionInput.value = '';
        
        // Add loading AI message
        const loadingDiv = document.createElement('div');
        loadingDiv.className = 'message ai-message';
        loadingDiv.id = 'loadingMsg';
        loadingDiv.innerHTML = `
            <div class="avatar">AI</div>
            <div class="bubble">思考中...</div>
        `;
        chatHistory.appendChild(loadingDiv);
        chatHistory.scrollTop = chatHistory.scrollHeight;

        try {
            const response = await fetch('/api/chat', {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/json'
                },
                body: JSON.stringify({ question })
            });

            chatHistory.removeChild(document.getElementById('loadingMsg'));

            if (response.ok) {
                const result = await response.json();
                addMessage(result.answer, false, result.contextUsed);
            } else {
                addMessage("❌ 連線異常或系統錯誤！");
            }
        } catch (error) {
            chatHistory.removeChild(document.getElementById('loadingMsg'));
            addMessage("❌ 發送失敗: " + error.message);
        }
    };

    sendBtn.addEventListener('click', sendQuestion);
    questionInput.addEventListener('keypress', (e) => {
        if (e.key === 'Enter') sendQuestion();
    });
});
